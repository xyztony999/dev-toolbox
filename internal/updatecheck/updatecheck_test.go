package updatecheck

import (
	"context"
	"encoding/json"
	"fmt"
	"io"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"

	"dev-toolbox/internal/clientsettings"
)

// 测试纪律（GC-05 / 产品纪律 9 / 契约 §5.1）：不访问真实网络——出站 HTTP
// 经 WithBaseURL 指向本地 httptest 服务器；设置文件经 DEVTOOLBOX_SETTINGS
// 重定向到临时目录，不写真实用户配置。

// isolate 把设置文件重定向到临时目录。
func isolate(t *testing.T) string {
	t.Helper()
	dir := t.TempDir()
	path := filepath.Join(dir, "settings.json")
	t.Setenv("DEVTOOLBOX_SETTINGS", path)
	return path
}

// baseTime 是测试冻结时钟的基准时刻。
var baseTime = time.Date(2026, 12, 25, 12, 0, 0, 0, time.UTC)

// fakeGitHub 模拟发布源：固定状态码与响应体，记录出站次数与请求头。
type fakeGitHub struct {
	mu       sync.Mutex
	requests atomic.Int64
	header   http.Header
	status   int
	body     string
	delay    time.Duration
}

func (f *fakeGitHub) ServeHTTP(w http.ResponseWriter, r *http.Request) {
	f.requests.Add(1)
	f.mu.Lock()
	f.header = r.Header.Clone()
	f.mu.Unlock()
	if f.delay > 0 {
		time.Sleep(f.delay)
	}
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(f.status)
	_, _ = io.WriteString(w, f.body)
}

func (f *fakeGitHub) hits() int64 { return f.requests.Load() }

func (f *fakeGitHub) userAgent() string {
	f.mu.Lock()
	defer f.mu.Unlock()
	return f.header.Get("User-Agent")
}

func (f *fakeGitHub) accept() string {
	f.mu.Lock()
	defer f.mu.Unlock()
	return f.header.Get("Accept")
}

func releaseBody(tag, htmlURL, published string, prerelease, draft bool) string {
	return fmt.Sprintf(`{"tag_name":%q,"html_url":%q,"published_at":%q,"prerelease":%t,"draft":%t}`,
		tag, htmlURL, published, prerelease, draft)
}

const (
	tagPage  = "https://github.com/xyztony999/dev-toolbox/releases/tag/v0.3.0"
	tagTime0 = "2026-12-24T10:00:00Z"
)

// newChecker 起本地测试服务器并注入 base URL 与冻结时钟；追加的用户
// Option 可覆盖缺省（如 WithTimeout / 步进时钟）。
func newChecker(t *testing.T, f *fakeGitHub, opts ...Option) *Checker {
	t.Helper()
	srv := httptest.NewServer(f)
	t.Cleanup(srv.Close)
	opts = append([]Option{
		WithBaseURL(srv.URL),
		WithNow(func() time.Time { return baseTime }),
	}, opts...)
	return NewChecker(opts...)
}

// stepClock 每次调用时钟前进一个 step（驱动 24h 窗口判定）。
func stepClock(step time.Duration) Option {
	n := 0
	return WithNow(func() time.Time {
		n++
		return baseTime.Add(time.Duration(n) * step)
	})
}

func wantRequests(t *testing.T, f *fakeGitHub, want int64) {
	t.Helper()
	if got := f.hits(); got != want {
		t.Fatalf("outbound requests = %d, want %d", got, want)
	}
}

func wantMessage(t *testing.T, got Result, want string) {
	t.Helper()
	if got.Message == nil || *got.Message != want {
		t.Fatalf("message = %v, want %q", got.Message, want)
	}
}

// ① 有更新：更高语义化版本 → updateAvailable，结果形状完整、状态已记录。
func TestUpdateAvailableFullShape(t *testing.T) {
	path := isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.3.0", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	got := c.Check(context.Background(), TriggerManual, "0.2.1")
	if got.Status != StatusUpdateAvailable {
		t.Fatalf("status = %s, want updateAvailable", got.Status)
	}
	if got.LatestVersion == nil || *got.LatestVersion != "0.3.0" {
		t.Fatalf("latestVersion = %v, want 0.3.0", got.LatestVersion)
	}
	if got.ReleaseURL == nil || *got.ReleaseURL != tagPage {
		t.Fatalf("releaseUrl = %v", got.ReleaseURL)
	}
	wantPublished := time.Date(2026, 12, 24, 10, 0, 0, 0, time.UTC)
	if got.PublishedAt == nil || !got.PublishedAt.Equal(wantPublished) {
		t.Fatalf("publishedAt = %v", got.PublishedAt)
	}
	if got.Message != nil {
		t.Fatalf("message must be null on updateAvailable, got %q", *got.Message)
	}
	if got.FromCache {
		t.Fatal("manual check must not be from cache")
	}
	if got.CurrentVersion != "0.2.1" || !got.CheckedAt.Equal(baseTime) {
		t.Fatalf("unexpected identity fields: %+v", got)
	}
	// 出站头：只带 Accept 与 User-Agent=DevToolbox/<version>（D0 规则 10）。
	if ua := f.userAgent(); ua != "DevToolbox/0.2.1" {
		t.Fatalf("user-agent = %q", ua)
	}
	if accept := f.accept(); accept != "application/vnd.github+json" {
		t.Fatalf("accept = %q", accept)
	}
	// 副作用：manual 也记录状态；状态写入不动 revision（§4.4.2b）。
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var stored map[string]any
	if err := json.Unmarshal(raw, &stored); err != nil {
		t.Fatal(err)
	}
	if stored["revision"] != float64(1) {
		t.Fatalf("state write must not bump revision, got %v", stored["revision"])
	}
	block, _ := stored["updateCheck"].(map[string]any)
	rec, _ := block["lastResult"].(map[string]any)
	if block == nil || rec["status"] != StatusUpdateAvailable {
		t.Fatalf("state not recorded: %s", raw)
	}
}

// ② 已是最新：同版本 → upToDate。
func TestUpToDate(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.2.1", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	got := c.Check(context.Background(), TriggerManual, "0.2.1")
	if got.Status != StatusUpToDate {
		t.Fatalf("status = %s, want upToDate", got.Status)
	}
	if got.LatestVersion == nil || *got.LatestVersion != "0.2.1" {
		t.Fatalf("latestVersion = %v", got.LatestVersion)
	}
	if got.Message != nil {
		t.Fatalf("message must be null on upToDate, got %q", *got.Message)
	}
}

// ③ 预发布与草稿不进入结果：releases/latest 天然排除；真值出现按
// 「无法比较」处理（unknown）。
func TestPrereleaseAndDraftIncomparable(t *testing.T) {
	for _, tc := range []struct {
		name string
		body string
	}{
		{"prerelease", releaseBody("v0.3.0-rc1", tagPage, tagTime0, true, false)},
		{"draft", releaseBody("v0.3.0", tagPage, tagTime0, false, true)},
	} {
		t.Run(tc.name, func(t *testing.T) {
			isolate(t)
			f := &fakeGitHub{status: http.StatusOK, body: tc.body}
			c := newChecker(t, f)
			got := c.Check(context.Background(), TriggerManual, "0.2.1")
			if got.Status != StatusUnknown {
				t.Fatalf("status = %s, want unknown", got.Status)
			}
			wantMessage(t, got, MsgBadLatestVer)
			if got.LatestVersion != nil || got.ReleaseURL != nil || got.PublishedAt != nil {
				t.Fatalf("unknown must not carry release fields: %+v", got)
			}
		})
	}
}

// ④ 限流：403/429 + 配额耗尽 → failed + 限流文案。
func TestRateLimited(t *testing.T) {
	for _, code := range []int{http.StatusForbidden, http.StatusTooManyRequests} {
		t.Run(fmt.Sprint(code), func(t *testing.T) {
			isolate(t)
			f := &fakeGitHub{status: code, body: `{"message":"API rate limit exceeded"}`}
			c := newChecker(t, f)
			got := c.Check(context.Background(), TriggerManual, "0.2.1")
			if got.Status != StatusFailed {
				t.Fatalf("status = %s, want failed", got.Status)
			}
			wantMessage(t, got, MsgRateLimited)
			if got.LatestVersion != nil || got.ReleaseURL != nil || got.PublishedAt != nil {
				t.Fatalf("failed must carry null release fields: %+v", got)
			}
		})
	}
}

// ⑤ 超时：挂起的服务器 + 注入的短超时 → failed + 超时文案（10s 常量
// 经 WithTimeout 注入调短，测试不等待真实 10 秒）。
func TestTimeout(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.3.0", tagPage, tagTime0, false, false), delay: 300 * time.Millisecond}
	c := newChecker(t, f, WithTimeout(20*time.Millisecond))
	got := c.Check(context.Background(), TriggerManual, "0.2.1")
	if got.Status != StatusFailed {
		t.Fatalf("status = %s, want failed", got.Status)
	}
	wantMessage(t, got, MsgTimeout)
}

// ⑥ 畸形响应：非 JSON / 缺关键字段 / 非预期状态码（404 除外）→ failed，
// 不猜「有更新」。
func TestMalformedResponses(t *testing.T) {
	cases := []struct {
		name   string
		status int
		body   string
	}{
		{"not json", http.StatusOK, "<html>gateway error</html>"},
		{"missing tag_name", http.StatusOK, `{"html_url":"` + tagPage + `"}`},
		{"missing html_url", http.StatusOK, `{"tag_name":"v0.3.0"}`},
		{"server error", http.StatusInternalServerError, `{"message":"boom"}`},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			isolate(t)
			f := &fakeGitHub{status: tc.status, body: tc.body}
			c := newChecker(t, f)
			got := c.Check(context.Background(), TriggerManual, "0.2.1")
			if got.Status != StatusFailed {
				t.Fatalf("status = %s, want failed", got.Status)
			}
			wantMessage(t, got, MsgBadResponse)
			if got.LatestVersion != nil {
				t.Fatal("failed must not guess latestVersion")
			}
		})
	}
}

// ⑦ 尚无发布（404）→ unknown + 说明文案。
func TestNoReleases(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusNotFound, body: `{"message":"Not Found"}`}
	c := newChecker(t, f)
	got := c.Check(context.Background(), TriggerManual, "0.2.1")
	if got.Status != StatusUnknown {
		t.Fatalf("status = %s, want unknown", got.Status)
	}
	wantMessage(t, got, MsgNoReleases)
	if got.LatestVersion != nil || got.ReleaseURL != nil || got.PublishedAt != nil {
		t.Fatalf("unknown(404) must carry null release fields: %+v", got)
	}
}

// 当前版本非合法语义化版本（开发构建等）→ unknown，不判定有更新；
// releaseUrl 置 null（发布页裁定），latestVersion 仍如实给出。
func TestBadCurrentVersion(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.3.0", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	got := c.Check(context.Background(), TriggerManual, "0.2.1-dev.1")
	if got.Status != StatusUnknown {
		t.Fatalf("status = %s, want unknown", got.Status)
	}
	wantMessage(t, got, MsgBadCurrentVer)
	if got.LatestVersion == nil || *got.LatestVersion != "0.3.0" {
		t.Fatalf("latestVersion = %v, want 0.3.0", got.LatestVersion)
	}
	if got.ReleaseURL != nil {
		t.Fatalf("unknown must keep releaseUrl null, got %v", *got.ReleaseURL)
	}
}

// published_at 缺失/畸形容忍为无值（null），不因此判失败。
func TestPublishedAtTolerated(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.3.0", tagPage, "", false, false)}
	c := newChecker(t, f)
	got := c.Check(context.Background(), TriggerManual, "0.2.1")
	if got.Status != StatusUpdateAvailable {
		t.Fatalf("status = %s", got.Status)
	}
	if got.PublishedAt != nil {
		t.Fatalf("publishedAt = %v, want null", got.PublishedAt)
	}
}

// 手动检查不受窗口限制：同窗口内两次 manual 各自实时出站。
func TestManualAlwaysRealtime(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.2.1", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	c.Check(context.Background(), TriggerManual, "0.2.1")
	c.Check(context.Background(), TriggerManual, "0.2.1")
	wantRequests(t, f, 2)
}

// ⑧ 窗口内不出站：auto 触发两次，第二次出站次数仍为 1 且 fromCache=true、
// checkedAt 为上次检查时间。
func TestAutoWindowNoOutbound(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.2.1", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	first := c.Check(context.Background(), TriggerAuto, "0.2.1")
	if first.FromCache {
		t.Fatal("first auto check with no prior state must go online")
	}
	second := c.Check(context.Background(), TriggerAuto, "0.2.1")
	wantRequests(t, f, 1)
	if !second.FromCache {
		t.Fatal("second auto check within window must be from cache")
	}
	if !second.CheckedAt.Equal(first.CheckedAt) {
		t.Fatalf("checkedAt = %v, want prior check time %v", second.CheckedAt, first.CheckedAt)
	}
	if second.Status != StatusUpToDate || second.Message != nil {
		t.Fatalf("cached result mismatch: %+v", second)
	}
}

// 窗口过期（24h 外）后 auto 恢复出站。
func TestAutoWindowExpiredFetchesAgain(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v0.2.1", tagPage, tagTime0, false, false)}
	c := newChecker(t, f, stepClock(25*time.Hour))
	c.Check(context.Background(), TriggerAuto, "0.2.1")
	c.Check(context.Background(), TriggerAuto, "0.2.1")
	wantRequests(t, f, 2)
}

// ⑨ 窗口内版本追平复核（INV-6）：缓存 updateAvailable 后升级到最新版本
// 再 auto 触发 → 不出站、按 upToDate 返回并覆盖状态。
func TestAutoWindowCatchUpRecheck(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v9.9.9", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	before := c.Check(context.Background(), TriggerAuto, "0.2.1")
	if before.Status != StatusUpdateAvailable {
		t.Fatalf("status = %s, want updateAvailable", before.Status)
	}
	caught := c.Check(context.Background(), TriggerAuto, "9.9.9")
	wantRequests(t, f, 1)
	if caught.Status != StatusUpToDate {
		t.Fatalf("status = %s, want upToDate after catch-up", caught.Status)
	}
	if !caught.FromCache {
		t.Fatal("catch-up recheck must not go online")
	}
	if caught.Message != nil || caught.LatestVersion == nil || *caught.LatestVersion != "9.9.9" {
		t.Fatalf("unexpected recheck result: %+v", caught)
	}
	// 状态已被覆盖为 upToDate：窗口内再次 auto 直接返回缓存结论。
	again := c.Check(context.Background(), TriggerAuto, "9.9.9")
	wantRequests(t, f, 1)
	if again.Status != StatusUpToDate || !again.FromCache {
		t.Fatalf("state must be overwritten to upToDate: %+v", again)
	}
}

// 开关门禁（D0 规则 3）：auto 且开关关闭时不出站——没有上次结果返回
// unknown + 专属文案；有上次结果原样返回；manual 不受开关影响。
func TestGateClosedNoOutbound(t *testing.T) {
	path := isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v9.9.9", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	if _, err := clientsettings.SetAutoCheckUpdates(false, 0); err != nil {
		t.Fatal(err)
	}
	disabled := c.Check(context.Background(), TriggerAuto, "0.2.1")
	wantRequests(t, f, 0)
	if disabled.Status != StatusUnknown || !disabled.FromCache {
		t.Fatalf("gate closed with no state: %+v", disabled)
	}
	wantMessage(t, disabled, MsgAutoDisabled)
	// 有上次结果：原样返回（不做追平复核），仍不出站。
	seeded := time.Date(2026, 12, 25, 10, 0, 0, 0, time.UTC)
	if err := clientsettings.SaveUpdateCheckState(clientsettings.UpdateCheckState{
		LastCheckedAt: seeded,
		LastResult: clientsettings.UpdateCheckRecord{
			Status:        StatusUpdateAvailable,
			LatestVersion: "9.9.9",
			ReleaseURL:    tagPage,
		},
	}); err != nil {
		t.Fatal(err)
	}
	cached := c.Check(context.Background(), TriggerAuto, "9.9.9")
	wantRequests(t, f, 0)
	if cached.Status != StatusUpdateAvailable || !cached.FromCache {
		t.Fatalf("gate closed with prior state: %+v", cached)
	}
	if !cached.CheckedAt.Equal(seeded) {
		t.Fatalf("checkedAt = %v, want seeded %v", cached.CheckedAt, seeded)
	}
	// manual 照常可用（D0 规则 3：手动按钮不受开关影响）。
	manual := c.Check(context.Background(), TriggerManual, "0.2.1")
	wantRequests(t, f, 1)
	if manual.Status != StatusUpdateAvailable || manual.FromCache {
		t.Fatalf("manual must bypass gate: %+v", manual)
	}
	_ = path
}

// 每条 message 文案逐字锁定（ER-04；契约 §4.4.2b message 是界面直显的
// 唯一文案来源）。
func TestMessageCopyVerbatim(t *testing.T) {
	cases := []struct {
		name string
		got  string
		want string
	}{
		{"network", MsgNetworkFailed, "没能连上 GitHub，请检查网络后重试"},
		{"timeout", MsgTimeout, "连接 GitHub 超时，请检查网络后重试"},
		{"rate limited", MsgRateLimited, "GitHub 暂时限制了访问次数，请一小时后再试"},
		{"bad response", MsgBadResponse, "GitHub 返回的数据看不懂，请稍后重试"},
		{"bad current version", MsgBadCurrentVer, "当前版本不是正式版本号，没法判断有没有更新"},
		{"bad latest version", MsgBadLatestVer, "最新发布版本的版本号看不懂，没法判断有没有更新"},
		{"no releases", MsgNoReleases, "GitHub 上还没有可查询的发布版本"},
		{"auto disabled", MsgAutoDisabled, "自动检查已关闭，可在关于页手动检查"},
	}
	for _, tc := range cases {
		if tc.got != tc.want {
			t.Fatalf("%s: message drifted: %q != %q", tc.name, tc.got, tc.want)
		}
	}
}

// 取消随 ctx 透传：取消后按网络失败归类（结果已无接收方，不panic即可）。
func TestCancelledContext(t *testing.T) {
	isolate(t)
	f := &fakeGitHub{status: http.StatusOK, body: releaseBody("v9.9.9", tagPage, tagTime0, false, false)}
	c := newChecker(t, f)
	ctx, cancel := context.WithCancel(context.Background())
	cancel()
	got := c.Check(ctx, TriggerManual, "0.2.1")
	if got.Status != StatusFailed {
		t.Fatalf("status = %s, want failed", got.Status)
	}
	wantMessage(t, got, MsgNetworkFailed)
}

// 版本比较表：解析（v 前缀容忍 / 非法形态拒绝）与逐段比较。
func TestVersionParseAndCompare(t *testing.T) {
	valid := map[string]semver{
		"0.2.1":  {0, 2, 1},
		"v0.2.1": {0, 2, 1},
		"V1.2.3": {1, 2, 3},
		"10.0.0": {10, 0, 0},
	}
	for in, want := range valid {
		got, ok := parseSemver(in)
		if !ok || got != want {
			t.Fatalf("parseSemver(%q) = %v,%v; want %v,true", in, got, ok, want)
		}
	}
	for _, in := range []string{"", "  ", "0.2", "0.2.1-rc1", "0.2.1+build", "a.b.c", "0.2.x", "0.2.1.4"} {
		if _, ok := parseSemver(in); ok {
			t.Fatalf("parseSemver(%q) must be invalid", in)
		}
	}
	order := []struct {
		a, b string
		want int
	}{
		{"0.2.1", "0.3.0", -1},
		{"0.10.0", "0.9.9", 1},
		{"1.0.0", "1.0.0", 0},
		{"0.2.2", "0.2.1", 1},
		{"2.0.0", "10.0.0", -1},
	}
	for _, tc := range order {
		a, _ := parseSemver(tc.a)
		b, _ := parseSemver(tc.b)
		if got := compareSemver(a, b); got != tc.want {
			t.Fatalf("compare(%s,%s) = %d, want %d", tc.a, tc.b, got, tc.want)
		}
	}
	if !strings.Contains(ReleaseURL, "repos/xyztony999/dev-toolbox/releases/latest") {
		t.Fatalf("release URL drifted: %s", ReleaseURL)
	}
}
