package ipc

import (
	"errors"

	"dev-toolbox/internal/gitidentity"
)

// git 域（35 方法）：凭据操作不回显 token、不进日志或事件（INV-4 /
// 产品纪律 3）；应用档案=全量覆盖语义；git 本身是身份事实源。
// git.keygenCreate / git.keySelect 的部分失败经 error.data.partial 携带
// KeygenResult（D-IPC-4；沿承 desktop.go:858-864）。

func (s *Service) handleGitBootstrap(call *Call) (any, error) {
	ctx := callOrBackground(call)
	store := gitStore()
	profiles, marks, listErr := gitidentity.ListProfiles(ctx, store)
	if listErr != nil {
		return nil, listErr
	}
	return map[string]any{
		"profiles":    profiles,
		"marks":       marks,
		"credentials": gitidentity.CredentialList(ctx, store, ""),
		"settings":    store.Settings,
	}, nil
}

func (s *Service) handleGitListProfiles(call *Call) (any, error) {
	profiles, marks, err := gitidentity.ListProfiles(callOrBackground(call), gitStore())
	if err != nil {
		return nil, err
	}
	return map[string]any{"profiles": profiles, "marks": marks}, nil
}

func (s *Service) handleGitSaveProfile(call *Call) (any, error) {
	var p struct {
		Profile gitidentity.Profile `json:"profile"`
		Confirm bool                `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	if err := p.Profile.Validate(); err != nil {
		return nil, err
	}
	if err := gitSaveProfileOp(p.Profile); err != nil {
		return nil, err
	}
	return p.Profile, nil
}

func (s *Service) handleGitRemoveProfile(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	err := gitidentity.RemoveProfile(callOrBackground(call), gitStore(), p.ID)
	return map[string]bool{"removed": err == nil}, err
}

func (s *Service) handleGitImportGlobalIdentity(call *Call) (any, error) {
	var p struct {
		AsID    string `json:"asId"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.ImportGlobalIdentity(callOrBackground(call), gitStore(), p.AsID)
}

func (s *Service) handleGitApplyProfile(call *Call) (any, error) {
	var p struct {
		ID      string   `json:"id"`
		Scope   string   `json:"scope"`
		Repos   []string `json:"repos"`
		DryRun  bool     `json:"dryRun"`
		Confirm bool     `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	ctx := callOrBackground(call)
	if p.DryRun {
		if p.Scope == "global" {
			// 全局预览走与全局应用相同的入口与返回结构，客户端无需
			// 区分两种预览形态（沿承 desktop.go:519-531）。
			changes, err := gitidentity.ApplyProfile(ctx, gitStore(), p.ID, "global", "", true)
			if err != nil {
				return nil, err
			}
			return map[string]any{"scope": "global", "changes": changes}, nil
		}
		if p.Scope == "local" && len(p.Repos) == 0 {
			p.Repos = []string{"."}
		}
		return gitidentity.ApplyToRepos(ctx, gitStore(), p.ID, p.Repos, true), nil
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	if p.Scope == "global" {
		changes, err := gitidentity.ApplyProfile(ctx, gitStore(), p.ID, "global", "", false)
		if err != nil {
			return nil, err
		}
		return map[string]any{"scope": "global", "changes": changes}, nil
	}
	if len(p.Repos) == 0 {
		p.Repos = []string{"."}
	}
	return gitidentity.ApplyToRepos(ctx, gitStore(), p.ID, p.Repos, false), nil
}

func (s *Service) handleGitEffectiveIdentity(call *Call) (any, error) {
	var p struct {
		Path   string `json:"path"`
		Prompt bool   `json:"prompt"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.ResolveEffective(callOrBackground(call), gitStore(), p.Path, p.Prompt)
}

func (s *Service) handleGitBindProfile(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Dir     string `json:"dir"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	profile, _, err := gitidentity.Bind(callOrBackground(call), gitStore(), p.ID, p.Dir)
	if err != nil {
		return nil, err
	}
	return profile, nil
}

func (s *Service) handleGitUnbindProfile(call *Call) (any, error) {
	var p struct {
		ID      string `json:"id"`
		Dir     string `json:"dir"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	profile, drift, err := gitidentity.Unbind(callOrBackground(call), gitStore(), p.ID, p.Dir)
	if err != nil {
		return nil, err
	}
	return map[string]any{"profile": profile, "drift": drift}, nil
}

func (s *Service) handleGitClearIdentity(call *Call) (any, error) {
	var p struct {
		Scope   string `json:"scope"`
		Path    string `json:"path"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.UnsetIdentity(callOrBackground(call), gitStore(), p.Scope, p.Path), nil
}

func (s *Service) handleGitScanRepos(call *Call) (any, error) {
	var p struct {
		Root  string `json:"root"`
		Depth int    `json:"depth"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	store, storeErr := gitidentity.Load()
	if storeErr != nil {
		return nil, storeErr
	}
	if p.Root == "" {
		p.Root = store.Settings.ScanRoot
	}
	if p.Root == "" {
		p.Root = "."
	}
	if p.Depth <= 0 {
		p.Depth = store.Settings.ScanDepth
	}
	return gitidentity.ScanRepos(callOrBackground(call), store, p.Root, p.Depth)
}

func (s *Service) handleGitSaveScanRoot(call *Call) (any, error) {
	var p struct {
		Root    string `json:"root"`
		Depth   int    `json:"depth"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	store, storeErr := gitidentity.Load()
	if storeErr != nil {
		return nil, storeErr
	}
	if err := gitidentity.SaveScanSettings(store, p.Root, p.Depth); err != nil {
		return nil, err
	}
	return store.Settings, nil
}

func (s *Service) handleGitImportScanFindings(call *Call) (any, error) {
	var p struct {
		Root    string   `json:"root"`
		Depth   int      `json:"depth"`
		Paths   []string `json:"paths"`
		DryRun  bool     `json:"dryRun"`
		Confirm bool     `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.DryRun && !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	store, storeErr := gitidentity.Load()
	if storeErr != nil {
		return nil, storeErr
	}
	if p.Root == "" {
		return nil, errors.New("GIT_SCAN_ROOT_INVALID: root required")
	}
	return gitidentity.ImportScanManuals(callOrBackground(call), store, p.Root, p.Depth, p.Paths, p.DryRun)
}

func (s *Service) handleGitAuditRepo(call *Call) (any, error) {
	var p struct {
		Repo              string `json:"repo"`
		ExpectedProfileID string `json:"expectedProfileId"`
		Strict            bool   `json:"strict"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.AuditRepo(callOrBackground(call), gitStore(), p.Repo, p.ExpectedProfileID)
}

func (s *Service) handleGitDoctor(call *Call) (any, error) {
	return gitidentity.GitDoctor(callOrBackground(call), gitStore())
}

func (s *Service) handleGitRemoteList(call *Call) (any, error) {
	var p struct {
		Repo string `json:"repo"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.RemoteList(callOrBackground(call), p.Repo)
}

func (s *Service) handleGitRemoteAdd(call *Call) (any, error) {
	var p struct {
		Repo    string `json:"repo"`
		Name    string `json:"name"`
		URL     string `json:"url"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.RemoteAdd(callOrBackground(call), p.Repo, p.Name, p.URL)
}

func (s *Service) handleGitRemoteRemove(call *Call) (any, error) {
	var p struct {
		Repo    string `json:"repo"`
		Name    string `json:"name"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.RemoteRemove(callOrBackground(call), p.Repo, p.Name)
}

func (s *Service) handleGitRemoteRename(call *Call) (any, error) {
	var p struct {
		Repo    string `json:"repo"`
		From    string `json:"from"`
		To      string `json:"to"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.RemoteRename(callOrBackground(call), p.Repo, p.From, p.To)
}

func (s *Service) handleGitRemoteSetUrl(call *Call) (any, error) {
	var p struct {
		Repo    string `json:"repo"`
		Name    string `json:"name"`
		URL     string `json:"url"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	return gitidentity.RemoteSetUrl(callOrBackground(call), p.Repo, p.Name, p.URL)
}

func (s *Service) handleGitMirrorList(call *Call) (any, error) {
	var p struct {
		Repo string `json:"repo"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.MirrorList(callOrBackground(call), p.Repo), nil
}

func (s *Service) handleGitMirrorSet(call *Call) (any, error) {
	var p struct {
		Repo      string `json:"repo"`
		Remote    string `json:"remote"`
		MirrorURL string `json:"mirrorUrl"`
		Confirm   bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	if p.Remote == "" {
		p.Remote = "origin"
	}
	if p.Repo == "" {
		p.Repo = "."
	}
	urls, err := gitidentity.MirrorSet(callOrBackground(call), p.Repo, p.Remote, p.MirrorURL)
	if err != nil {
		return nil, err
	}
	return map[string]any{"remote": p.Remote, "pushUrls": urls}, nil
}

func (s *Service) handleGitMirrorUnset(call *Call) (any, error) {
	var p struct {
		Repo    string `json:"repo"`
		Remote  string `json:"remote"`
		Confirm bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	if p.Remote == "" {
		p.Remote = "origin"
	}
	if p.Repo == "" {
		p.Repo = "."
	}
	removed, err := gitidentity.MirrorUnset(callOrBackground(call), p.Repo, p.Remote)
	if err != nil {
		return nil, err
	}
	return map[string]any{"remote": p.Remote, "removed": removed}, nil
}

func (s *Service) handleGitCredentialList(call *Call) (any, error) {
	var p struct {
		Host string `json:"host"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	// 清单只含 host/username 提示，无密文（INV-4）。
	return gitidentity.CredentialList(callOrBackground(call), gitStore(), p.Host), nil
}

func (s *Service) handleGitCredentialLogin(call *Call) (any, error) {
	var p struct {
		Host     string `json:"host"`
		Username string `json:"username"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	username, err := gitidentity.CredentialLogin(callOrBackground(call), gitStore(), p.Host, p.Username)
	if err != nil {
		return nil, err
	}
	// 不回 token（产品纪律 3）。
	return map[string]string{"host": p.Host, "username": username}, nil
}

func (s *Service) handleGitCredentialSet(call *Call) (any, error) {
	var p struct {
		Host     string `json:"host"`
		Username string `json:"username"`
		Token    string `json:"token"`
		Confirm  bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	// 一次性通道：token 仅在本帧内有效，处理即清零，不进日志/事件
	// （沿承 desktop.go:810-814）。
	token := p.Token
	err := gitidentity.CredentialStore(callOrBackground(call), gitStore(), p.Host, p.Username, token)
	p.Token = ""
	token = ""
	if err != nil {
		return nil, err
	}
	return nil, nil
}

func (s *Service) handleGitCredentialRemove(call *Call) (any, error) {
	var p struct {
		Host     string `json:"host"`
		Username string `json:"username"`
		Confirm  bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	if !p.Confirm {
		return nil, errors.New(codeConfirmationRequired)
	}
	if err := gitidentity.CredentialErase(callOrBackground(call), gitStore(), p.Host, p.Username); err != nil {
		return nil, err
	}
	return map[string]string{"host": p.Host}, nil
}

func (s *Service) handleGitLegacyPreview(call *Call) (any, error) {
	return gitidentity.PreviewLegacy(callOrBackground(call), gitStore())
}

func (s *Service) handleGitLegacyImport(call *Call) (any, error) {
	var p struct {
		SourceDigest  string   `json:"sourceDigest"`
		ProfileIDs    []string `json:"profileIds"`
		ConfirmBackup bool     `json:"confirmBackup"`
		ConfirmImport bool     `json:"confirmImport"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.LegacyImport(callOrBackground(call), gitStore(), p.SourceDigest, p.ProfileIDs, p.ConfirmBackup, p.ConfirmImport)
}

// keygen/key 选型族 --------------------------------------------------------

func (s *Service) handleGitKeygenOptions(call *Call) (any, error) {
	return gitidentity.KeygenOptionsProbe(callOrBackground(call), gitidentity.KeygenTools{}), nil
}

func (s *Service) handleGitKeygenPreview(call *Call) (any, error) {
	var p gitidentity.KeygenCreateRequest
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.KeygenPreview(callOrBackground(call), gitStore(), gitidentity.KeygenTools{}, p)
}

func (s *Service) handleGitKeygenCreate(call *Call) (any, error) {
	var p gitidentity.KeygenCreateRequest
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	result, err := gitidentity.KeygenCreate(callOrBackground(call), gitStore(), gitidentity.KeygenTools{}, p)
	if err != nil {
		if partial, ok := err.(*gitidentity.KeygenProfileWriteError); ok {
			// 部分失败：密钥已落盘而档案更新失败；partial=KeygenResult。
			return nil, &PartialError{Partial: partial.Result, Err: errors.New(codeKeygenProfileWrite + ": " + partial.Error())}
		}
		return nil, err
	}
	return result, nil
}

func (s *Service) handleGitKeyList(call *Call) (any, error) {
	var p struct {
		KeyType string `json:"keyType"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.KeyList(callOrBackground(call), gitidentity.KeygenTools{}, p.KeyType)
}

func (s *Service) handleGitKeySelect(call *Call) (any, error) {
	var p struct {
		ProfileID     string `json:"profileId"`
		KeyType       string `json:"keyType"`
		ID            string `json:"id"`
		EnableGpgSign *bool  `json:"enableGpgSign"`
		Confirm       bool   `json:"confirm"`
	}
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	result, err := gitidentity.KeySelect(callOrBackground(call), gitStore(), gitidentity.KeygenTools{}, p.ProfileID, p.KeyType, p.ID, p.EnableGpgSign, p.Confirm)
	if err != nil {
		if partial, ok := err.(*gitidentity.KeygenProfileWriteError); ok {
			return nil, &PartialError{Partial: partial.Result, Err: errors.New(codeKeygenProfileWrite + ": " + partial.Error())}
		}
		return nil, err
	}
	return result, nil
}

func (s *Service) handleGitKeyExport(call *Call) (any, error) {
	var p gitidentity.KeyExportRequest
	if err := decodeParams(call.Params, &p); err != nil {
		return nil, err
	}
	return gitidentity.KeyExport(callOrBackground(call), gitidentity.KeygenTools{}, p)
}
