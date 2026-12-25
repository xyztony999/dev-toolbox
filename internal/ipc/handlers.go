package ipc

import "dev-toolbox/internal/runtimeinstall"

// buildHandlers 汇总全部方法（§4.4.1 清单）：4 个通道/服务方法 + 69 个
// 继承方法 + 2 个检查更新方法（v1.2 增量，§4.4.2b）。继承方法名/参数/
// 结果/稳定错误码与旧桥接（internal/desktop invoke）逐一等价——迁移基线
// 零改名（D-IPC-2/3）。
//
// 退役项不注册（§4.4.4）：app.pickFolder、runtime.install.events 及
// 5 个窗口机制绑定——未知方法一律 -32601（data.code=OPERATION_NOT_ALLOWED）。
func buildHandlers(svc *Service) map[string]Handler {
	h := map[string]Handler{
		// 通道与服务（新增，§4.4.2）
		"service.ping":        svc.handlePing,
		"channel.subscribe":   svc.handleSubscribe,
		"channel.unsubscribe": svc.handleUnsubscribe,
		// settings 域（8，v1.2 增 setUpdateCheck）
		"settings.get":                 svc.handleSettingsGet,
		"settings.toolStatuses":        svc.handleSettingsToolStatuses,
		"settings.setTheme":            svc.handleSettingsSetTheme,
		"settings.addSourceProject":    svc.handleSettingsAddSourceProject,
		"settings.removeSourceProject": svc.handleSettingsRemoveSourceProject,
		"settings.exportSnapshot":      svc.handleSettingsExportSnapshot,
		"settings.importSnapshot":      svc.handleSettingsImportSnapshot,
		"settings.setUpdateCheck":      svc.handleSettingsSetUpdateCheck,
		// project 域（7）
		"project.list":            svc.handleProjectList,
		"project.scanToolVersion": svc.handleProjectScanToolVersion,
		"project.scanPreview":     svc.handleProjectScanPreview,
		"project.register":        svc.handleProjectRegister,
		"project.get":             svc.handleProjectGet,
		"project.rescan":          svc.handleProjectRescan,
		"project.unregister":      svc.handleProjectUnregister,
		// app 域（3，v1.2 增 checkUpdate）
		"app.info":        svc.handleAppInfo,
		"app.open":        svc.handleAppOpen,
		"app.checkUpdate": svc.handleAppCheckUpdate,
		// runtime 域（13）
		"runtime.getUserState":       svc.handleRuntimeGetUserState,
		"runtime.discover":           svc.handleRuntimeDiscover,
		"runtime.inspectPath":        svc.handleRuntimeInspectPath,
		"runtime.register":           svc.handleRuntimeRegister,
		"runtime.setGlobalDefault":   svc.handleRuntimeSetGlobalDefault,
		"runtime.toolConfigRead":     svc.handleRuntimeToolConfigRead,
		"runtime.toolConfigWrite":    svc.handleRuntimeToolConfigWrite,
		"runtime.removeInstallation": svc.handleRuntimeRemoveInstallation,
		"runtime.install.options":    svc.handleRuntimeInstallOptions,
		"runtime.install.preview":    svc.handleRuntimeInstallPreview,
		"runtime.install.start":      svc.handleRuntimeInstallStart,
		"runtime.install.status":     svc.handleRuntimeInstallStatus,
		"runtime.install.cancel":     svc.handleRuntimeInstallCancel,
		// legacy 域（3）
		"legacy.inspectDevSwitch":       svc.handleLegacyInspectDevSwitch,
		"legacy.previewDevSwitchImport": svc.handleLegacyPreviewDevSwitchImport,
		"legacy.importDevSwitch":        svc.handleLegacyImportDevSwitch,
		// git 域（35）
		"git.bootstrap":            svc.handleGitBootstrap,
		"git.listProfiles":         svc.handleGitListProfiles,
		"git.saveProfile":          svc.handleGitSaveProfile,
		"git.removeProfile":        svc.handleGitRemoveProfile,
		"git.importGlobalIdentity": svc.handleGitImportGlobalIdentity,
		"git.applyProfile":         svc.handleGitApplyProfile,
		"git.effectiveIdentity":    svc.handleGitEffectiveIdentity,
		"git.bindProfile":          svc.handleGitBindProfile,
		"git.unbindProfile":        svc.handleGitUnbindProfile,
		"git.clearIdentity":        svc.handleGitClearIdentity,
		"git.scanRepos":            svc.handleGitScanRepos,
		"git.saveScanRoot":         svc.handleGitSaveScanRoot,
		"git.importScanFindings":   svc.handleGitImportScanFindings,
		"git.auditRepo":            svc.handleGitAuditRepo,
		"git.gitDoctor":            svc.handleGitDoctor,
		"git.remoteList":           svc.handleGitRemoteList,
		"git.remoteAdd":            svc.handleGitRemoteAdd,
		"git.remoteRemove":         svc.handleGitRemoteRemove,
		"git.remoteRename":         svc.handleGitRemoteRename,
		"git.remoteSetUrl":         svc.handleGitRemoteSetUrl,
		"git.mirrorList":           svc.handleGitMirrorList,
		"git.mirrorSet":            svc.handleGitMirrorSet,
		"git.mirrorUnset":          svc.handleGitMirrorUnset,
		"git.credentialList":       svc.handleGitCredentialList,
		"git.credentialLogin":      svc.handleGitCredentialLogin,
		"git.credentialSet":        svc.handleGitCredentialSet,
		"git.credentialRemove":     svc.handleGitCredentialRemove,
		"git.legacyPreview":        svc.handleGitLegacyPreview,
		"git.legacyImport":         svc.handleGitLegacyImport,
		"git.keygenOptions":        svc.handleGitKeygenOptions,
		"git.keygenPreview":        svc.handleGitKeygenPreview,
		"git.keygenCreate":         svc.handleGitKeygenCreate,
		"git.keyList":              svc.handleGitKeyList,
		"git.keySelect":            svc.handleGitKeySelect,
		"git.keyExport":            svc.handleGitKeyExport,
		// session 域（2）
		"session.preview": svc.handleSessionPreview,
		"session.open":    svc.handleSessionOpen,
		// ssh-access。方法名与契约一致，不改既有方法。
		"ssh.key.list":              svc.handleSSHKeyList,
		"ssh.key.public":            svc.handleSSHKeyPublic,
		"ssh.key.generate":          svc.handleSSHKeyGenerate,
		"ssh.key.import":            svc.handleSSHKeyImport,
		"ssh.key.setStatus":         svc.handleSSHKeySetStatus,
		"ssh.host.list":             svc.handleSSHHostList,
		"ssh.host.get":              svc.handleSSHHostGet,
		"ssh.host.save":             svc.handleSSHHostSave,
		"ssh.host.setStatus":        svc.handleSSHHostSetStatus,
		"ssh.host.probe":            svc.handleSSHHostProbe,
		"ssh.password.set":          svc.handleSSHPasswordSet,
		"ssh.password.clear":        svc.handleSSHPasswordClear,
		"ssh.repo.list":             svc.handleSSHRepoList,
		"ssh.repo.save":             svc.handleSSHRepoSave,
		"ssh.grant.list":            svc.handleSSHGrantList,
		"ssh.grant.create":          svc.handleSSHGrantCreate,
		"ssh.grant.update":          svc.handleSSHGrantUpdate,
		"ssh.grant.setStatus":       svc.handleSSHGrantSetStatus,
		"ssh.execution.start":       svc.handleSSHExecutionStart,
		"ssh.execution.wait":        svc.handleSSHExecutionWait,
		"ssh.execution.confirm":     svc.handleSSHExecutionConfirm,
		"ssh.execution.cancel":      svc.handleSSHExecutionCancel,
		"ssh.execution.get":         svc.handleSSHExecutionGet,
		"ssh.execution.listPending": svc.handleSSHExecutionListPending,
		"ssh.settings.get":          svc.handleSSHSettingsGet,
		"ssh.settings.set":          svc.handleSSHSettingsSet,
	}
	// 事件通知发布挂钩（§4.5）：install 事件由安装管理器 sink 直推
	// 订阅方；sink 必须快速非阻塞（入队 + 背压策略），不作任何业务处理。
	runtimeinstall.Default.SetSink(svc.hub.PublishInstall)
	return h
}
