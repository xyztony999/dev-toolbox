package ipc

import (
	"errors"

	"dev-toolbox/internal/project"
)

// project 域（7 方法）+ app 域（2 方法）：只读扫描纪律不变（产品纪律 7：
// 扫描只读，不执行项目 scripts/Wrapper/hooks）。

func (s *Service) handleProjectList(call *Call) (any, error) {
	return project.List()
}

func (s *Service) handleProjectScanToolVersion(call *Call) (any, error) {
	return map[string]string{"version": project.ScanToolVersion}, nil
}

func (s *Service) handleProjectScanPreview(call *Call) (any, error) {
	var p struct {
		RootPath string `json:"rootPath"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return project.ScanPreview(callOrBackground(call), p.RootPath)
}

func (s *Service) handleProjectRegister(call *Call) (any, error) {
	var p struct {
		RootPath       string `json:"rootPath"`
		DisplayName    string `json:"displayName"`
		CandidateID    string `json:"candidateId"`
		EvidenceDigest string `json:"expectedEvidenceDigest"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	item, _, err := project.Register(callOrBackground(call), p.RootPath, p.DisplayName, p.CandidateID, p.EvidenceDigest)
	if err != nil {
		return nil, err
	}
	return item, nil
}

func (s *Service) handleProjectGet(call *Call) (any, error) {
	var p struct {
		ID string `json:"id"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return project.Get(p.ID)
}

func (s *Service) handleProjectRescan(call *Call) (any, error) {
	var p struct {
		ID       string `json:"projectId"`
		Revision uint64 `json:"expectedRevision"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return project.Rescan(callOrBackground(call), p.ID, p.Revision)
}

func (s *Service) handleProjectUnregister(call *Call) (any, error) {
	var p struct {
		ID       string `json:"projectId"`
		Revision uint64 `json:"expectedRevision"`
		Confirm  bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	removed, err := project.Unregister(p.ID, p.Revision)
	if err != nil {
		return nil, err
	}
	return map[string]bool{"removed": removed}, nil
}

// app 域 -----------------------------------------------------------------

func (s *Service) handleAppInfo(call *Call) (any, error) {
	return clientInfo()
}

func (s *Service) handleAppOpen(call *Call) (any, error) {
	var p struct {
		Kind   string `json:"kind"`
		Target string `json:"target"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if err := openClientTarget(p.Kind, p.Target); err != nil {
		return nil, err
	}
	return nil, nil
}
