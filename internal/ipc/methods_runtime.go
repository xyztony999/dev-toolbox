package ipc

import (
	"dev-toolbox/internal/runtimecatalog"
	"dev-toolbox/internal/runtimeinstall"
	"dev-toolbox/internal/toolconfig"
	"dev-toolbox/internal/userstate"
)

// runtime 域（13 方法）+ legacy 域（3 方法）。长时操作 install.start 的
// 事件经 event.install 推送（§4.5）；install.cancel 幂等（D-IPC-8）：
// 任务已终态时返回当前终态不报错（runtimeinstall.Manager.Cancel 语义）。
// install.events 拉取已退役（§4.4.4）——重连对齐走 runtime.install.status。

func (s *Service) handleRuntimeGetUserState(call *Call) (any, error) {
	return userstate.Get()
}

func (s *Service) handleRuntimeDiscover(call *Call) (any, error) {
	var p struct {
		Tools []string `json:"tools"`
		Roots []string `json:"roots"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimecatalog.Discover(callOrBackground(call), p.Tools, p.Roots)
}

func (s *Service) handleRuntimeInspectPath(call *Call) (any, error) {
	var p struct {
		Tool string `json:"tool"`
		Home string `json:"home"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimecatalog.Inspect(p.Tool, p.Home, "user")
}

func (s *Service) handleRuntimeRegister(call *Call) (any, error) {
	var p struct {
		Candidates       []runtimecatalog.CandidateRef `json:"candidates"`
		ExpectedRevision uint64                        `json:"expectedRevision"`
		Confirm          bool                          `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	state, counts, err := runtimecatalog.Register(callOrBackground(call), p.Candidates, p.ExpectedRevision, p.Confirm)
	if err != nil {
		return nil, err
	}
	return map[string]any{"state": state, "counts": counts}, nil
}

func (s *Service) handleLegacyInspectDevSwitch(call *Call) (any, error) {
	return userstate.InspectLegacy()
}

func (s *Service) handleLegacyPreviewDevSwitchImport(call *Call) (any, error) {
	return userstate.PreviewLegacy(callOrBackground(call))
}

func (s *Service) handleLegacyImportDevSwitch(call *Call) (any, error) {
	var p struct {
		ExpectedDigest string `json:"expectedSourceDigest"`
		ConfirmBackup  bool   `json:"confirmBackup"`
		ConfirmImport  bool   `json:"confirmImport"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return userstate.ImportLegacy(callOrBackground(call), userstate.ImportOptions{ExpectedDigest: p.ExpectedDigest, ConfirmBackup: p.ConfirmBackup, ConfirmImport: p.ConfirmImport})
}

func (s *Service) handleRuntimeSetGlobalDefault(call *Call) (any, error) {
	var p struct {
		Runtime        string `json:"runtime"`
		InstallationID string `json:"installationId"`
		Revision       uint64 `json:"expectedRevision"`
		Confirm        bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return userstate.SetGlobalDefault(p.Runtime, p.InstallationID, p.Revision, p.Confirm)
}

func (s *Service) handleRuntimeToolConfigRead(call *Call) (any, error) {
	var p struct {
		Tool string `json:"tool"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return toolconfig.Read(callOrBackground(call), p.Tool)
}

func (s *Service) handleRuntimeToolConfigWrite(call *Call) (any, error) {
	var p struct {
		Tool    string `json:"tool"`
		Key     string `json:"key"`
		Value   string `json:"value"`
		Unset   bool   `json:"unset"`
		DryRun  bool   `json:"dryRun"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return toolconfig.Set(callOrBackground(call), p.Tool, p.Key, p.Value, p.Unset, p.DryRun, p.Confirm)
}

func (s *Service) handleRuntimeRemoveInstallation(call *Call) (any, error) {
	var p struct {
		ID          string `json:"id"`
		Revision    uint64 `json:"expectedRevision"`
		DeleteFiles bool   `json:"deleteFiles"`
		DryRun      bool   `json:"dryRun"`
		Confirm     bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.RemoveInstallation(p.ID, p.Revision, p.DeleteFiles, p.DryRun, p.Confirm)
}

// runtime.install.*（长时任务族）-------------------------------------------

func (s *Service) handleRuntimeInstallOptions(call *Call) (any, error) {
	var p struct {
		Tool string `json:"tool"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.Default.Options(p.Tool)
}

func (s *Service) handleRuntimeInstallPreview(call *Call) (any, error) {
	var p struct {
		Tool             string `json:"tool"`
		Selector         string `json:"selector"`
		Mirror           string `json:"mirror"`
		ExpectedRevision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.Default.Preview(callOrBackground(call), p.Tool, p.Selector, p.Mirror, p.ExpectedRevision)
}

func (s *Service) handleRuntimeInstallStart(call *Call) (any, error) {
	var p struct {
		PlanID           string `json:"planId"`
		PlanDigest       string `json:"planDigest"`
		ExpectedRevision uint64 `json:"expectedRevision"`
		Confirm          bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.Default.Start(p.PlanID, p.PlanDigest, p.ExpectedRevision, p.Confirm)
}

func (s *Service) handleRuntimeInstallStatus(call *Call) (any, error) {
	var p struct {
		TaskID string `json:"taskId"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.Default.Status(p.TaskID)
}

func (s *Service) handleRuntimeInstallCancel(call *Call) (any, error) {
	var p struct {
		TaskID string `json:"taskId"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return runtimeinstall.Default.Cancel(p.TaskID)
}
