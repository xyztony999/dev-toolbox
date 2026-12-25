package ipc

import (
	"context"
	"errors"
	"net/url"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"time"

	"dev-toolbox/internal/clientsettings"
	"dev-toolbox/internal/gitidentity"
	"dev-toolbox/internal/project"
)

// helpers.go 迁移自 internal/desktop（desktop.go/git_ops.go）的应用服务
// 编排助手：设置视图拼装、源项目兼容入口、app.open 白名单、app.info。
// 这些编排属于服务层（GC-01：CLI/GUI/客户端共用同一服务），不随
// WebView 宿主退役。

const timeFormatRFC3339 = time.RFC3339

func osPID() int { return os.Getpid() }

// gitStore 加载身份档案仓；损坏或缺文件时回退内存空仓，读操作仍可
// 应答，写操作仅在显式 confirm 后落盘（沿承 git_ops.go）。
func gitStore() *gitidentity.Store {
	store, err := gitidentity.Load()
	if err != nil {
		return gitidentity.NewStore()
	}
	return store
}

func gitSaveProfileOp(profile gitidentity.Profile) error {
	store, err := gitidentity.Load()
	if err != nil {
		return err
	}
	if err := store.Upsert(profile); err != nil {
		return err
	}
	return store.Save()
}

// clientInfo 是 app.info 结果（desktop.go:942-958 等价）。
func clientInfo() (map[string]string, error) {
	base, err := os.UserConfigDir()
	if err != nil {
		return nil, err
	}
	dir := filepath.Join(base, "DevToolbox")
	return map[string]string{
		"version":         ServiceVersion,
		"scanToolVersion": project.ScanToolVersion,
		"configDir":       dir,
		"projectStore":    filepath.Join(dir, "projects.json"),
		"runtimeState":    filepath.Join(dir, "user-runtime-state.json"),
		"gitIdentity":     filepath.Join(dir, "git-identity.json"),
		"os":              runtime.GOOS,
		"arch":            runtime.GOARCH,
	}, nil
}

// settingsView 把 clientsettings + project 清单拼成设置页视图
// （desktop.go:960-996 等价；sourceProjects 由 projects.json 提供；
// v1.2 起视图新增 autoCheckUpdates 字段，缺省 true——契约 §4.4.3）。
func settingsView() (map[string]any, error) {
	current, err := clientsettings.Get()
	if err != nil {
		return nil, err
	}
	return settingsViewFrom(current)
}

func settingsViewFrom(current clientsettings.Settings) (map[string]any, error) {
	items, err := project.List()
	if err != nil {
		return nil, err
	}
	source := make([]map[string]any, 0, len(items))
	for _, item := range items {
		binding := string(item.Binding)
		if binding == "" {
			binding = string(project.BindingLocal)
		}
		source = append(source, map[string]any{
			"path":    item.RootPath,
			"label":   item.DisplayName,
			"binding": binding,
			"note":    "",
		})
	}
	return map[string]any{
		"schema":           current.Schema,
		"revision":         current.Revision,
		"theme":            current.Theme,
		"customAccent":     current.CustomAccent,
		"autoCheckUpdates": current.AutoCheckEnabled(),
		"sourceProjects":   source,
		"snapshots":        current.Snapshots,
	}, nil
}

// addSourceProjectCompat = scan + register + SetBinding 的内部聚合
// （desktop.go:998-1023 等价）。
func addSourceProjectCompat(ctx context.Context, root, label, binding string) (map[string]any, error) {
	root = strings.TrimSpace(root)
	if root == "" {
		return nil, errors.New("CLIENT_SETTINGS_PATH_INVALID: path required")
	}
	candidate, err := project.ScanPreview(ctx, root)
	if err != nil {
		return nil, err
	}
	item, _, err := project.Register(ctx, root, label, candidate.ID, candidate.EvidenceDigest)
	if err != nil {
		return nil, err
	}
	want := project.ProjectBinding(binding)
	if want == "" {
		want = project.BindingLocal
	}
	if want.Valid() && item.Binding != want {
		item, _, err = project.SetBinding(item.ID, want, item.Revision)
		if err != nil {
			return nil, err
		}
	}
	_ = item
	return settingsView()
}

func removeSourceProjectCompat(root string, expectedRevision uint64) (map[string]any, bool, error) {
	root = strings.TrimSpace(root)
	items, err := project.List()
	if err != nil {
		return nil, false, err
	}
	for _, item := range items {
		if !sameProjectPath(item.RootPath, root) {
			continue
		}
		rev := item.Revision
		if expectedRevision != 0 {
			rev = expectedRevision
		}
		removed, err := project.Unregister(item.ID, rev)
		if err != nil {
			return nil, false, err
		}
		view, err := settingsView()
		return view, removed, err
	}
	view, err := settingsView()
	return view, false, err
}

func sameProjectPath(a, b string) bool {
	left, errA := filepath.Abs(a)
	right, errB := filepath.Abs(b)
	if errA != nil || errB != nil {
		return filepath.Clean(a) == filepath.Clean(b)
	}
	return strings.EqualFold(filepath.Clean(left), filepath.Clean(right))
}

// openClientTarget 是 app.open 的白名单守卫（desktop.go:1059-1084 等价）：
// repo 仅 DevToolbox 的 GitHub 页面，config 仅本产品数据目录。
func openClientTarget(kind, target string) error {
	target = strings.TrimSpace(target)
	switch kind {
	case "repo":
		parsed, err := url.Parse(target)
		if err != nil || parsed.Scheme != "https" || parsed.Host != "github.com" || !strings.HasPrefix(parsed.Path, "/xyztony999/dev-toolbox") {
			return errors.New("只能打开 DevToolbox 的仓库页面")
		}
		return startOpen(target)
	case "config":
		base, err := os.UserConfigDir()
		if err != nil {
			return err
		}
		dir := filepath.Clean(filepath.Join(base, "DevToolbox"))
		if filepath.Clean(target) != dir {
			return errors.New("只能打开 DevToolbox 的数据目录")
		}
		if err := os.MkdirAll(dir, 0o700); err != nil {
			return err
		}
		return startOpen(dir)
	default:
		return errors.New(codeOperationNotAllowed)
	}
}

func startOpen(target string) error {
	switch runtime.GOOS {
	case "windows":
		if strings.HasPrefix(target, "https://") {
			return exec.Command("rundll32", "url.dll,FileProtocolHandler", target).Start()
		}
		return exec.Command("explorer", target).Start()
	case "darwin":
		return exec.Command("open", target).Start()
	default:
		return exec.Command("xdg-open", target).Start()
	}
}
