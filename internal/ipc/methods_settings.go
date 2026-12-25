package ipc

import (
	"context"
	"errors"

	"dev-toolbox/internal/clientsettings"
)

// settings 域（§4.4.3）：参数/结果/错误与 desktop.go invoke()
// 逐一等价。设置视图结构 = schema/revision/theme/customAccent/
// autoCheckUpdates（v1.2 新增，缺省 true）/sourceProjects[]/snapshots[]
// （desktop.go:988-995 基线 + v1.2 增量）。
//
// settings.setTheme / addSourceProject / removeSourceProject /
// importSnapshot 成功后发布 event.settings（提示其他出口重拉
// settings.get，FR-P02-03；§4.5）。v1.2 的 settings.setUpdateCheck
// 同样发布（见 methods_update.go）。

func (s *Service) handleSettingsGet(call *Call) (any, error) {
	return settingsView()
}

func (s *Service) handleSettingsToolStatuses(call *Call) (any, error) {
	ctx := callOrBackground(call)
	return clientsettings.ToolStatuses(ctx, clientsettings.ToolStatusOptions{AllowPathLookup: true}), nil
}

func (s *Service) handleSettingsSetTheme(call *Call) (any, error) {
	var p struct {
		Mode             string `json:"mode"`
		Accent           string `json:"accent"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	updated, err := clientsettings.SetTheme(clientsettings.ThemeMode(p.Mode), p.Accent, p.ExpectedRevision)
	if err != nil {
		return nil, err
	}
	s.hub.PublishSettings(updated.Revision)
	return settingsViewFrom(updated)
}

func (s *Service) handleSettingsAddSourceProject(call *Call) (any, error) {
	var p struct {
		Path             string `json:"path"`
		Label            string `json:"label"`
		Note             string `json:"note"`
		Binding          string `json:"binding"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	_ = p.Note
	_ = p.ExpectedRevision
	view, err := addSourceProjectCompat(callOrBackground(call), p.Path, p.Label, p.Binding)
	if err != nil {
		return nil, err
	}
	s.hub.PublishSettings(viewRevision(view))
	return view, nil
}

func (s *Service) handleSettingsRemoveSourceProject(call *Call) (any, error) {
	var p struct {
		Path             string `json:"path"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	view, removed, err := removeSourceProjectCompat(p.Path, p.ExpectedRevision)
	if err != nil {
		return nil, err
	}
	s.hub.PublishSettings(viewRevision(view))
	return map[string]any{"settings": view, "removed": removed}, nil
}

func (s *Service) handleSettingsExportSnapshot(call *Call) (any, error) {
	var p struct {
		Label                 string `json:"label"`
		IncludeSharedProjects bool   `json:"includeSharedProjects"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	_ = p.IncludeSharedProjects // 共享过滤已迁入 project.SummarizeShared
	snap, err := clientsettings.ExportSnapshot(p.Label)
	if err != nil {
		return nil, err
	}
	payload, err := clientsettings.SnapshotBytes(snap)
	if err != nil {
		return nil, err
	}
	return map[string]any{"snapshot": snap, "payload": string(payload)}, nil
}

func (s *Service) handleSettingsImportSnapshot(call *Call) (any, error) {
	var p struct {
		Payload          string `json:"payload"`
		Confirm          bool   `json:"confirm"`
		ConfirmBackup    bool   `json:"confirmBackup"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	updated, record, err := clientsettings.ImportSnapshot([]byte(p.Payload), p.ExpectedRevision)
	if err != nil {
		return nil, err
	}
	view, err := settingsViewFrom(updated)
	if err != nil {
		return nil, err
	}
	s.hub.PublishSettings(updated.Revision)
	return map[string]any{"settings": view, "record": record, "backedUp": p.ConfirmBackup}, nil
}

// viewRevision 从设置视图 map 取 revision（发布事件用）；缺失按 0。
func viewRevision(view map[string]any) uint64 {
	switch v := view["revision"].(type) {
	case uint64:
		return v
	case float64:
		return uint64(v)
	case int:
		return uint64(v)
	default:
		return 0
	}
}

// callOrBackground 取调用 ctx（连接断开时取消）；nil 时回退 Background。
func callOrBackground(call *Call) context.Context {
	if call.Ctx != nil {
		return call.Ctx
	}
	return context.Background()
}
