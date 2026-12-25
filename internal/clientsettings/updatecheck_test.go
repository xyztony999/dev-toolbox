package clientsettings

import (
	"encoding/json"
	"os"
	"strings"
	"testing"
	"time"
)

// 检查更新的设置面测试（GC-05）：全部落 DEVTOOLBOX_SETTINGS 隔离路径。
// 状态值用字面量——本包不得反向依赖 updatecheck（引擎依赖本包）。

var updateSeedTime = time.Date(2026, 12, 25, 10, 0, 0, 0, time.UTC)

func seedUpdateState(t *testing.T) {
	t.Helper()
	if err := SaveUpdateCheckState(UpdateCheckState{
		LastCheckedAt: updateSeedTime,
		LastResult: UpdateCheckRecord{
			Status:        "updateAvailable",
			LatestVersion: "9.9.9",
			ReleaseURL:    "https://github.com/xyztony999/dev-toolbox/releases/tag/v9.9.9",
		},
	}); err != nil {
		t.Fatal(err)
	}
}

// 设置缺键默认为开：文件无 autoCheckUpdates 键 → AutoCheckEnabled()=true，
// 且键保持「缺键」形态（不被读路径固化）。
func TestAutoCheckMissingKeyDefaultsOn(t *testing.T) {
	path := isolate(t)
	got, err := Get()
	if err != nil {
		t.Fatal(err)
	}
	if !got.AutoCheckEnabled() || got.AutoCheckUpdates != nil {
		t.Fatalf("fresh defaults: enabled=%v ptr=%v", got.AutoCheckEnabled(), got.AutoCheckUpdates)
	}
	if err := os.WriteFile(path, []byte(`{"schema":1,"revision":7,"theme":"dark","snapshots":[]}`), 0o600); err != nil {
		t.Fatal(err)
	}
	got, err = Get()
	if err != nil {
		t.Fatal(err)
	}
	if !got.AutoCheckEnabled() {
		t.Fatal("missing key must default to on (契约 §4.4.3 缺省 true)")
	}
	if got.AutoCheckUpdates != nil {
		t.Fatal("missing key must stay nil on read; bool field would misread the default")
	}
	if got.Revision != 7 || got.Theme != ThemeDark {
		t.Fatalf("unexpected settings: %+v", got)
	}
}

func TestSetAutoCheckUpdatesPersistsAndBumpsRevision(t *testing.T) {
	path := isolate(t)
	updated, err := SetAutoCheckUpdates(false, 0)
	if err != nil {
		t.Fatal(err)
	}
	if updated.Revision != 2 || updated.AutoCheckEnabled() {
		t.Fatalf("unexpected result: %+v", updated)
	}
	raw, err := os.ReadFile(path)
	if err != nil {
		t.Fatal(err)
	}
	var stored map[string]any
	if err := json.Unmarshal(raw, &stored); err != nil {
		t.Fatal(err)
	}
	if stored["autoCheckUpdates"] != false {
		t.Fatalf("explicit false must persist to disk: %s", raw)
	}
	// 同值写入仍成功、revision 继续 +1（与既有写方法家族同语义）。
	again, err := SetAutoCheckUpdates(false, updated.Revision)
	if err != nil {
		t.Fatal(err)
	}
	if again.Revision != 3 {
		t.Fatalf("revision = %d, want 3", again.Revision)
	}
	// 显式重开。
	reopened, err := SetAutoCheckUpdates(true, again.Revision)
	if err != nil {
		t.Fatal(err)
	}
	if !reopened.AutoCheckEnabled() {
		t.Fatalf("re-open failed: %+v", reopened)
	}
}

func TestSetAutoCheckUpdatesRevisionConflict(t *testing.T) {
	isolate(t)
	if _, err := SetAutoCheckUpdates(true, 99); err != ErrConflict {
		t.Fatalf("expected ErrConflict, got %v", err)
	}
}

// 状态写入不动 revision（契约 §4.4.2b：UpdateCheckState 写入不发事件、
// 不递增乐观锁基线）。
func TestSaveUpdateCheckStateKeepsRevision(t *testing.T) {
	isolate(t)
	seedUpdateState(t)
	got, err := Get()
	if err != nil {
		t.Fatal(err)
	}
	if got.Revision != 1 {
		t.Fatalf("state write must not bump revision, got %d", got.Revision)
	}
	if got.UpdateCheck == nil ||
		got.UpdateCheck.LastResult.Status != "updateAvailable" ||
		got.UpdateCheck.LastResult.LatestVersion != "9.9.9" ||
		!got.UpdateCheck.LastCheckedAt.Equal(updateSeedTime) {
		t.Fatalf("state round-trip mismatch: %+v", got.UpdateCheck)
	}
	// 覆盖写同样不动 revision。
	if err := SaveUpdateCheckState(UpdateCheckState{
		LastCheckedAt: updateSeedTime,
		LastResult:    UpdateCheckRecord{Status: "failed", Message: "没能连上 GitHub，请检查网络后重试"},
	}); err != nil {
		t.Fatal(err)
	}
	got, err = Get()
	if err != nil {
		t.Fatal(err)
	}
	if got.Revision != 1 || got.UpdateCheck.LastResult.Status != "failed" {
		t.Fatalf("overwrite mismatch: revision=%d result=%+v", got.Revision, got.UpdateCheck)
	}
}

// Gate 1 断言 2 的回归：快照导出不含 updateCheck 与 autoCheckUpdates。
func TestSnapshotExportOmitsUpdateState(t *testing.T) {
	isolate(t)
	isolateProjects(t)
	if _, err := SetAutoCheckUpdates(false, 0); err != nil {
		t.Fatal(err)
	}
	seedUpdateState(t)
	snap, err := ExportSnapshot("demo")
	if err != nil {
		t.Fatal(err)
	}
	payload, err := SnapshotBytes(snap)
	if err != nil {
		t.Fatal(err)
	}
	for _, forbidden := range []string{"updateCheck", "autoCheckUpdates", "lastCheckedAt", "lastResult", "9.9.9"} {
		if strings.Contains(string(payload), forbidden) {
			t.Fatalf("snapshot must not contain %q: %s", forbidden, payload)
		}
	}
}

// Gate 1 断言 2 的回归：快照导入不清掉 updateCheck 与 autoCheckUpdates
// （read-modify-write 全结构回写，显式字段之外原样保留）。
func TestSnapshotImportPreservesUpdateState(t *testing.T) {
	isolate(t)
	isolateProjects(t)
	if _, err := SetAutoCheckUpdates(false, 0); err != nil {
		t.Fatal(err)
	}
	seedUpdateState(t)
	snap, err := ExportSnapshot("demo")
	if err != nil {
		t.Fatal(err)
	}
	data, err := SnapshotBytes(snap)
	if err != nil {
		t.Fatal(err)
	}
	got, _, err := ImportSnapshot(data, 0)
	if err != nil {
		t.Fatal(err)
	}
	if got.AutoCheckEnabled() {
		t.Fatal("autoCheckUpdates=false must survive import")
	}
	if got.UpdateCheck == nil ||
		got.UpdateCheck.LastResult.LatestVersion != "9.9.9" ||
		!got.UpdateCheck.LastCheckedAt.Equal(updateSeedTime) {
		t.Fatalf("updateCheck must survive import: %+v", got.UpdateCheck)
	}
}

// 其他写方法（SetTheme）的读-改-写不得抹掉开关与状态区块。
func TestSetThemePreservesUpdateState(t *testing.T) {
	isolate(t)
	seedUpdateState(t)
	updated, err := SetTheme(ThemeDark, "", 1)
	if err != nil {
		t.Fatal(err)
	}
	if updated.UpdateCheck == nil {
		t.Fatal("SetTheme must preserve updateCheck block")
	}
	if _, err := SetAutoCheckUpdates(false, updated.Revision); err != nil {
		t.Fatal(err)
	}
	if _, err := SetTheme(ThemeLight, "", 3); err != nil {
		t.Fatal(err)
	}
	got, err := Get()
	if err != nil {
		t.Fatal(err)
	}
	if got.AutoCheckEnabled() || got.UpdateCheck == nil || got.UpdateCheck.LastResult.LatestVersion != "9.9.9" {
		t.Fatalf("write paths must not lose update state: %+v", got)
	}
}
