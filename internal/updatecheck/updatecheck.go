// Package updatecheck 实现检查更新引擎（契约 §4.4.2b / D-IPC-13）：只读
// 查询 GitHub Releases 最新正式版、X.Y.Z 语义化版本比较、24 小时自动检查
// 窗口与开关门禁、上次检查记录的持久化。
//
// 规则单一来源在本包（产品纪律 4 / GC-01 / GC-16）：IPC 处理器与 CLI
// `dev-toolbox update` 进程内直调同一实现，客户端只触发与展示。检查失败
// 是业务结果（status=failed + 人话 message），不返回错误、不走错误帧、
// 不新增稳定码（GC-15）。
//
// 出站纪律（D0 规则 10 / §3.4）：匿名只读 GET 最新正式版端点，不用
// token；请求头只带 Accept 与 User-Agent=DevToolbox/<version>，不带任何
// 本机信息；10 秒超时，走默认 transport（系统代理生效）。出站 base URL
// 经 WithBaseURL 注入——测试指向本地测试服务器，绝不访问真实网络
// （GC-05 / 产品纪律 9）。
package updatecheck

import (
	"context"
	"encoding/json"
	"errors"
	"io"
	"net"
	"net/http"
	"strings"
	"time"

	"dev-toolbox/internal/clientsettings"
)

// 契约常量（§3.4 配置项：均为编译期常量，无用户可改配置文件）。
const (
	// ReleaseURL 发布源：GitHub 最新正式版端点（预发布与草稿天然排除）。
	// 不做用户配置；测试经 WithBaseURL 指向本地服务器。
	ReleaseURL = "https://api.github.com/repos/xyztony999/dev-toolbox/releases/latest"

	// OutboundTimeout 出站 HTTP 超时（10 秒，测试可经 WithTimeout 调短）。
	OutboundTimeout = 10 * time.Second

	// AutoCheckWindow 自动检查窗口（24 小时；窗口内 auto 触发不出站）。
	AutoCheckWindow = 24 * time.Hour
)

// 触发方式（app.updateCheckTrigger）。CLI 恒按 manual 语义实时请求。
const (
	TriggerManual = "manual"
	TriggerAuto   = "auto"
)

// 结果状态四终态（app.updateCheckStatus）。「未检查 / 检查中」是客户端
// UI 过程态，不在本包（PRD §7.4）。
const (
	StatusUpToDate        = "upToDate"
	StatusUpdateAvailable = "updateAvailable"
	StatusUnknown         = "unknown"
	StatusFailed          = "failed"
)

// 用户可见文案（ER-04）。契约 §4.4.2b：message 是界面直显的唯一文案来源，
// 表外的 message 界面一律直显原文、不包装——文案集中定义在此处，逐字使用。
const (
	MsgNetworkFailed = "没能连上 GitHub，请检查网络后重试"
	MsgTimeout       = "连接 GitHub 超时，请检查网络后重试"
	MsgRateLimited   = "GitHub 暂时限制了访问次数，请一小时后再试"
	MsgBadResponse   = "GitHub 返回的数据看不懂，请稍后重试"
	MsgBadCurrentVer = "当前版本不是正式版本号，没法判断有没有更新"
	MsgBadLatestVer  = "最新发布版本的版本号看不懂，没法判断有没有更新"
	MsgNoReleases    = "GitHub 上还没有可查询的发布版本"
	MsgAutoDisabled  = "自动检查已关闭，可在关于页手动检查"
)

// Result 是 app.checkUpdate 的结果，JSON 形状即管道帧与 CLI stdout 的形状
// （camelCase，§4.4.2b 八字段）。契约标 string? 的可空字段用指针承载：
// 无值时输出 null 而不是省略键，保证 stdout 形状稳定。fromCache 是响应
// 元数据（I-3），不进持久化的 UpdateCheckResult 值对象。
type Result struct {
	Status         string     `json:"status"`
	CurrentVersion string     `json:"currentVersion"`
	LatestVersion  *string    `json:"latestVersion"`
	ReleaseURL     *string    `json:"releaseUrl"`
	PublishedAt    *time.Time `json:"publishedAt"`
	CheckedAt      time.Time  `json:"checkedAt"`
	FromCache      bool       `json:"fromCache"`
	Message        *string    `json:"message"`
}

// Checker 是更新检查引擎。实例无内存状态（窗口真值在 settings.json，
// 每次触发先读文件、不在内存持第二真值——契约 §4.1 UpdateCheckState 行），
// 可并发复用；并发检查由设置文件锁串行化写入，后写覆盖先写（契约幂等）。
type Checker struct {
	baseURL string
	timeout time.Duration
	now     func() time.Time
	client  *http.Client
}

// Option 是 Checker 构造选项（GC-04 可测试注入点）。
type Option func(*Checker)

// WithBaseURL 覆盖出站 base URL。仅测试注入：指向本地测试服务器，
// 不访问真实网络；生产留空用 ReleaseURL 常量。
func WithBaseURL(url string) Option {
	return func(c *Checker) { c.baseURL = url }
}

// WithTimeout 覆盖出站超时（测试可调短，沿 GC-12 阈值可注入精神）。
func WithTimeout(d time.Duration) Option {
	return func(c *Checker) { c.timeout = d }
}

// WithNow 替换时钟（测试冻结/推进时间，驱动 24h 窗口判定）。
func WithNow(now func() time.Time) Option {
	return func(c *Checker) { c.now = now }
}

// NewChecker 构造引擎；零参即契约缺省（10s 超时、默认 transport——系统
// 代理生效）。
func NewChecker(opts ...Option) *Checker {
	c := &Checker{
		baseURL: ReleaseURL,
		timeout: OutboundTimeout,
		now: func() time.Time {
			return time.Now().UTC()
		},
		client: &http.Client{Timeout: OutboundTimeout},
	}
	for _, opt := range opts {
		opt(c)
	}
	c.client.Timeout = c.timeout
	return c
}

// Check 执行一次更新检查（§4.4.2b）。trigger=manual 恒实时请求；
// trigger=auto 先过开关门禁再查 24h 窗口。返回值即业务结果——网络失败/
// 超时/限流/畸形响应/无法比较都以 status + message 表达，本方法不返回
// Go error（检查失败不走错误帧，GC-15）。
func (c *Checker) Check(ctx context.Context, trigger, currentVersion string) Result {
	now := c.now()
	settings, err := clientsettings.Get()
	if err != nil {
		// 设置不可读（损坏/路径异常）：门禁按缺省开、无上次结果继续，
		// 检查本身不受影响（失败也如实呈现而不是吞掉）。
		settings = clientsettings.New()
	}
	state := settings.UpdateCheck

	if trigger == TriggerAuto {
		if !settings.AutoCheckEnabled() {
			// 开关门禁（D0 规则 3）：不做任何出站请求；有上次结果就返回
			// 它，没有返回 unknown + 提示去关于页手动检查。
			if state != nil {
				return cachedResult(currentVersion, *state)
			}
			return unknownResult(currentVersion, now, MsgAutoDisabled, true)
		}
		if state != nil && now.Sub(state.LastCheckedAt) < AutoCheckWindow {
			// 窗口命中（INV-6）：不出站；返回缓存前先与当下服务版本复核，
			// 已追平按 upToDate 返回并覆盖状态——升级后的首次自动检查即
			// 清除「有新版本」，无需等窗口过期。
			if refreshed, ok := catchUpResult(currentVersion, *state); ok {
				c.record(refreshed)
				return refreshed
			}
			return cachedResult(currentVersion, *state)
		}
	}
	// manual 恒实时；auto 窗口外实时。
	result := c.checkRemote(ctx, currentVersion, now)
	c.record(result)
	return result
}

// githubRelease 是发布源响应中被消费的字段（防腐于本包内，§6 集成边界）。
type githubRelease struct {
	TagName     string `json:"tag_name"`
	HTMLURL     string `json:"html_url"`
	PublishedAt string `json:"published_at"`
	Prerelease  bool   `json:"prerelease"`
	Draft       bool   `json:"draft"`
}

// checkRemote 出站查询并比较。code 非 0 表示已收到 HTTP 响应（含非 200）。
func (c *Checker) checkRemote(ctx context.Context, currentVersion string, now time.Time) Result {
	rel, code, err := c.fetch(ctx, currentVersion)
	if err != nil {
		switch {
		case code == http.StatusForbidden || code == http.StatusTooManyRequests:
			// GitHub 匿名额度耗尽（限流响应头随 403/429 下发）。
			return failedResult(currentVersion, now, MsgRateLimited)
		case code == http.StatusNotFound:
			// 尚无任何正式版：unknown，不猜「有更新」也不显示 latest。
			return unknownResult(currentVersion, now, MsgNoReleases, false)
		case code != 0:
			// 其余非预期状态码：畸形类失败。
			return failedResult(currentVersion, now, MsgBadResponse)
		}
		// 传输层失败：区分超时与网络失败（10s 客户端超时经 url.Error
		// 暴露 net.Error.Timeout()）。
		message := MsgNetworkFailed
		var ne net.Error
		if errors.As(err, &ne) && ne.Timeout() {
			message = MsgTimeout
		}
		return failedResult(currentVersion, now, message)
	}
	// releases/latest 天然排除预发布与草稿；遇真值按「无法比较」处理
	// 以防万一（unknown，不判定有更新）。
	if rel.Prerelease || rel.Draft {
		return unknownResult(currentVersion, now, MsgBadLatestVer, false)
	}
	if rel.TagName == "" || rel.HTMLURL == "" {
		// 缺关键字段：畸形响应，failed，不猜「有更新」。
		return failedResult(currentVersion, now, MsgBadResponse)
	}
	latest, ok := parseSemver(rel.TagName)
	if !ok {
		return unknownResult(currentVersion, now, MsgBadLatestVer, false)
	}
	result := Result{CurrentVersion: currentVersion, CheckedAt: now}
	// latestVersion = tag 去 v 前缀（契约 §4.4.2b）。
	label := strings.TrimPrefix(strings.TrimSpace(rel.TagName), "v")
	result.LatestVersion = &label
	result.ReleaseURL = &rel.HTMLURL
	if published, ok := parseTime(rel.PublishedAt); ok {
		result.PublishedAt = &published
	}
	current, ok := parseSemver(currentVersion)
	if !ok {
		// 当前版本非合法语义化版本（开发构建等）：unknown。releaseUrl
		// 按「发布页裁定」置 null（unknown 态界面不出现「打开发布页」）。
		result.Status = StatusUnknown
		result.ReleaseURL = nil
		result.Message = strPtr(MsgBadCurrentVer)
		return result
	}
	if compareSemver(current, latest) >= 0 {
		result.Status = StatusUpToDate
		return result
	}
	result.Status = StatusUpdateAvailable
	return result
}

// fetch 出站查询：匿名只读 GET，标准 Accept 与 User-Agent，不带任何本机
// 信息。code=0 表示未收到 HTTP 响应（传输层失败）。
func (c *Checker) fetch(ctx context.Context, currentVersion string) (githubRelease, int, error) {
	req, err := http.NewRequestWithContext(ctx, http.MethodGet, c.baseURL, nil)
	if err != nil {
		return githubRelease{}, 0, err
	}
	req.Header.Set("Accept", "application/vnd.github+json")
	req.Header.Set("User-Agent", "DevToolbox/"+currentVersion)
	resp, err := c.client.Do(req)
	if err != nil {
		return githubRelease{}, 0, err
	}
	defer resp.Body.Close()
	code := resp.StatusCode
	// 最新正式版响应很小；上限只是防御（畸形超长响应落进解析失败分支）。
	body, err := io.ReadAll(io.LimitReader(resp.Body, 1<<20))
	if err != nil {
		return githubRelease{}, code, err
	}
	if code != http.StatusOK {
		return githubRelease{}, code, errors.New("unexpected status")
	}
	var rel githubRelease
	if err := json.Unmarshal(body, &rel); err != nil {
		return githubRelease{}, code, err
	}
	return rel, code, nil
}

// catchUpResult 实现 INV-6 复核：缓存为「有新版本」且当下服务版本已追平
// 缓存 latest 时，按 upToDate 返回（其余情形返回 ok=false，走缓存原样）。
func catchUpResult(currentVersion string, state clientsettings.UpdateCheckState) (Result, bool) {
	rec := state.LastResult
	if rec.Status != StatusUpdateAvailable || rec.LatestVersion == "" {
		return Result{}, false
	}
	current, okCurrent := parseSemver(currentVersion)
	latest, okLatest := parseSemver(rec.LatestVersion)
	if !okCurrent || !okLatest || compareSemver(current, latest) < 0 {
		return Result{}, false
	}
	result := cachedResult(currentVersion, state)
	result.Status = StatusUpToDate
	result.Message = nil
	return result, true
}

// cachedResult 从持久化的上次结果构造响应（窗口命中 / 开关关闭不出站）：
// currentVersion 填当下服务版本，checkedAt 取上次检查时间，fromCache=true。
func cachedResult(currentVersion string, state clientsettings.UpdateCheckState) Result {
	rec := state.LastResult
	result := Result{
		Status:         rec.Status,
		CurrentVersion: currentVersion,
		CheckedAt:      state.LastCheckedAt,
		FromCache:      true,
	}
	if rec.LatestVersion != "" {
		result.LatestVersion = strPtr(rec.LatestVersion)
	}
	if rec.ReleaseURL != "" {
		result.ReleaseURL = strPtr(rec.ReleaseURL)
	}
	if rec.PublishedAt != nil {
		result.PublishedAt = rec.PublishedAt
	}
	if rec.Message != "" {
		result.Message = strPtr(rec.Message)
	}
	return result
}

// record 持久化本次终态结果（§4.4.2b 副作用：manual 与 auto 完成检查后都
// 记录，使窗口内后续 auto 不必重复联网）。写入失败不改变本次返回结果；
// 并发检查由设置文件锁串行化，后写覆盖先写（契约幂等）。
func (c *Checker) record(result Result) {
	_ = clientsettings.SaveUpdateCheckState(clientsettings.UpdateCheckState{
		LastCheckedAt: result.CheckedAt,
		LastResult: clientsettings.UpdateCheckRecord{
			Status:        result.Status,
			LatestVersion: deref(result.LatestVersion),
			ReleaseURL:    deref(result.ReleaseURL),
			PublishedAt:   result.PublishedAt,
			Message:       deref(result.Message),
		},
	})
}

// parseTime 解析 RFC3339 发布时间；缺失/畸形容忍为无值（不因此判失败）。
func parseTime(s string) (time.Time, bool) {
	s = strings.TrimSpace(s)
	if s == "" {
		return time.Time{}, false
	}
	t, err := time.Parse(time.RFC3339, s)
	if err != nil {
		return time.Time{}, false
	}
	return t.UTC(), true
}

func strPtr(s string) *string { return &s }

func deref(s *string) string {
	if s == nil {
		return ""
	}
	return *s
}

func failedResult(currentVersion string, at time.Time, message string) Result {
	return Result{
		Status:         StatusFailed,
		CurrentVersion: currentVersion,
		CheckedAt:      at,
		Message:        strPtr(message),
	}
}

func unknownResult(currentVersion string, at time.Time, message string, fromCache bool) Result {
	return Result{
		Status:         StatusUnknown,
		CurrentVersion: currentVersion,
		CheckedAt:      at,
		FromCache:      fromCache,
		Message:        strPtr(message),
	}
}
