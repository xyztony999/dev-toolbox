namespace DevToolbox.Client.Core.Rpc;

/// <summary>
/// RPC 方法名常量。client-framework 既有方法名原样保留（迁移基线零改名）。
/// v1.2 检查更新增量：app.checkUpdate 与 settings.setUpdateCheck 按域插入（client-framework 段共 75 个，
/// session.open 仍居段末）；ssh-access 的 ssh.* 追加在既有方法之后，不插入、不改旧名。
/// app.pickFolder 与 runtime.install.events 已退役，不在此列。
/// 本页不调用 ssh.execution.start / ssh.execution.wait（只给 MCP）；常量仍列入，避免方法表缺项。
/// </summary>
public static class Op
{
    // 通道与服务（新增 4）
    public const string ServiceHello = "service.hello";
    public const string ServicePing = "service.ping";
    public const string ChannelSubscribe = "channel.subscribe";
    public const string ChannelUnsubscribe = "channel.unsubscribe";

    // settings（8；含 v1.2 检查更新增量 settings.setUpdateCheck）
    public const string SettingsGet = "settings.get";
    public const string SettingsToolStatuses = "settings.toolStatuses";
    public const string SettingsSetTheme = "settings.setTheme";
    public const string SettingsAddSourceProject = "settings.addSourceProject";
    public const string SettingsRemoveSourceProject = "settings.removeSourceProject";
    public const string SettingsExportSnapshot = "settings.exportSnapshot";
    public const string SettingsImportSnapshot = "settings.importSnapshot";
    public const string SettingsSetUpdateCheck = "settings.setUpdateCheck";

    // project（7）
    public const string ProjectList = "project.list";
    public const string ProjectScanToolVersion = "project.scanToolVersion";
    public const string ProjectScanPreview = "project.scanPreview";
    public const string ProjectRegister = "project.register";
    public const string ProjectGet = "project.get";
    public const string ProjectRescan = "project.rescan";
    public const string ProjectUnregister = "project.unregister";

    // app（3；app.pickFolder 退役；含 v1.2 检查更新增量 app.checkUpdate）
    public const string AppInfo = "app.info";
    public const string AppOpen = "app.open";
    public const string AppCheckUpdate = "app.checkUpdate";

    // runtime（14）
    public const string RuntimeGetUserState = "runtime.getUserState";
    public const string RuntimeDiscover = "runtime.discover";
    public const string RuntimeInspectPath = "runtime.inspectPath";
    public const string RuntimeRegister = "runtime.register";
    public const string RuntimeSetGlobalDefault = "runtime.setGlobalDefault";
    public const string RuntimeToolConfigRead = "runtime.toolConfigRead";
    public const string RuntimeToolConfigWrite = "runtime.toolConfigWrite";
    public const string RuntimeRemoveInstallation = "runtime.removeInstallation";
    public const string RuntimeInstallOptions = "runtime.install.options";
    public const string RuntimeInstallPreview = "runtime.install.preview";
    public const string RuntimeInstallStart = "runtime.install.start";
    public const string RuntimeInstallStatus = "runtime.install.status";
    public const string RuntimeInstallCancel = "runtime.install.cancel";

    // legacy（3）
    public const string LegacyInspectDevSwitch = "legacy.inspectDevSwitch";
    public const string LegacyPreviewDevSwitchImport = "legacy.previewDevSwitchImport";
    public const string LegacyImportDevSwitch = "legacy.importDevSwitch";

    // git（35）
    public const string GitBootstrap = "git.bootstrap";
    public const string GitListProfiles = "git.listProfiles";
    public const string GitSaveProfile = "git.saveProfile";
    public const string GitRemoveProfile = "git.removeProfile";
    public const string GitImportGlobalIdentity = "git.importGlobalIdentity";
    public const string GitApplyProfile = "git.applyProfile";
    public const string GitEffectiveIdentity = "git.effectiveIdentity";
    public const string GitBindProfile = "git.bindProfile";
    public const string GitUnbindProfile = "git.unbindProfile";
    public const string GitClearIdentity = "git.clearIdentity";
    public const string GitScanRepos = "git.scanRepos";
    public const string GitSaveScanRoot = "git.saveScanRoot";
    public const string GitImportScanFindings = "git.importScanFindings";
    public const string GitAuditRepo = "git.auditRepo";
    public const string GitGitDoctor = "git.gitDoctor";
    public const string GitRemoteList = "git.remoteList";
    public const string GitRemoteAdd = "git.remoteAdd";
    public const string GitRemoteRemove = "git.remoteRemove";
    public const string GitRemoteRename = "git.remoteRename";
    public const string GitRemoteSetUrl = "git.remoteSetUrl";
    public const string GitMirrorList = "git.mirrorList";
    public const string GitMirrorSet = "git.mirrorSet";
    public const string GitMirrorUnset = "git.mirrorUnset";
    public const string GitCredentialList = "git.credentialList";
    public const string GitCredentialLogin = "git.credentialLogin";
    public const string GitCredentialSet = "git.credentialSet";
    public const string GitCredentialRemove = "git.credentialRemove";
    public const string GitLegacyPreview = "git.legacyPreview";
    public const string GitLegacyImport = "git.legacyImport";
    public const string GitKeygenOptions = "git.keygenOptions";
    public const string GitKeygenPreview = "git.keygenPreview";
    public const string GitKeygenCreate = "git.keygenCreate";
    public const string GitKeyList = "git.keyList";
    public const string GitKeySelect = "git.keySelect";
    public const string GitKeyExport = "git.keyExport";

    // session（2）
    public const string SessionPreview = "session.preview";
    public const string SessionOpen = "session.open";

    // ssh-access（追加在既有方法之后；名称与 api-ssh-access.md 一致）
    public const string SshKeyList = "ssh.key.list";
    public const string SshKeyPublic = "ssh.key.public";
    public const string SshKeyGenerate = "ssh.key.generate";
    public const string SshKeyImport = "ssh.key.import";
    public const string SshKeySetStatus = "ssh.key.setStatus";
    public const string SshHostList = "ssh.host.list";
    public const string SshHostGet = "ssh.host.get";
    public const string SshHostSave = "ssh.host.save";
    public const string SshHostSetStatus = "ssh.host.setStatus";
    public const string SshHostProbe = "ssh.host.probe";
    public const string SshPasswordSet = "ssh.password.set";
    public const string SshPasswordClear = "ssh.password.clear";
    public const string SshRepoList = "ssh.repo.list";
    public const string SshRepoSave = "ssh.repo.save";
    public const string SshGrantList = "ssh.grant.list";
    public const string SshGrantCreate = "ssh.grant.create";
    public const string SshGrantUpdate = "ssh.grant.update";
    public const string SshGrantSetStatus = "ssh.grant.setStatus";
    public const string SshExecutionStart = "ssh.execution.start";
    public const string SshExecutionWait = "ssh.execution.wait";
    public const string SshExecutionConfirm = "ssh.execution.confirm";
    public const string SshExecutionCancel = "ssh.execution.cancel";
    public const string SshExecutionGet = "ssh.execution.get";
    public const string SshExecutionListPending = "ssh.execution.listPending";
    public const string SshSettingsGet = "ssh.settings.get";
    public const string SshSettingsSet = "ssh.settings.set";

    /// <summary>事件通知（服务→客户端，须订阅）。</summary>
    public const string EventInstall = "event.install";
    public const string EventSettings = "event.settings";
    public const string EventSshConfirm = "event.sshConfirm";

    /// <summary>全部方法名（既有方法在前，ssh.* 追加在末尾）。</summary>
    public static IReadOnlyList<string> All { get; } = new[]
    {
        ServiceHello, ServicePing, ChannelSubscribe, ChannelUnsubscribe,
        SettingsGet, SettingsToolStatuses, SettingsSetTheme, SettingsAddSourceProject,
        SettingsRemoveSourceProject, SettingsExportSnapshot, SettingsImportSnapshot,
        SettingsSetUpdateCheck,
        ProjectList, ProjectScanToolVersion, ProjectScanPreview, ProjectRegister,
        ProjectGet, ProjectRescan, ProjectUnregister,
        AppInfo, AppOpen, AppCheckUpdate,
        RuntimeGetUserState, RuntimeDiscover, RuntimeInspectPath, RuntimeRegister,
        RuntimeSetGlobalDefault, RuntimeToolConfigRead, RuntimeToolConfigWrite,
        RuntimeRemoveInstallation, RuntimeInstallOptions, RuntimeInstallPreview,
        RuntimeInstallStart, RuntimeInstallStatus, RuntimeInstallCancel,
        LegacyInspectDevSwitch, LegacyPreviewDevSwitchImport, LegacyImportDevSwitch,
        GitBootstrap, GitListProfiles, GitSaveProfile, GitRemoveProfile,
        GitImportGlobalIdentity, GitApplyProfile, GitEffectiveIdentity, GitBindProfile,
        GitUnbindProfile, GitClearIdentity, GitScanRepos, GitSaveScanRoot,
        GitImportScanFindings, GitAuditRepo, GitGitDoctor,
        GitRemoteList, GitRemoteAdd, GitRemoteRemove, GitRemoteRename, GitRemoteSetUrl,
        GitMirrorList, GitMirrorSet, GitMirrorUnset,
        GitCredentialList, GitCredentialLogin, GitCredentialSet, GitCredentialRemove,
        GitLegacyPreview, GitLegacyImport, GitKeygenOptions, GitKeygenPreview,
        GitKeygenCreate, GitKeyList, GitKeySelect, GitKeyExport,
        SessionPreview, SessionOpen,
        SshKeyList, SshKeyPublic, SshKeyGenerate, SshKeyImport, SshKeySetStatus,
        SshHostList, SshHostGet, SshHostSave, SshHostSetStatus, SshHostProbe,
        SshPasswordSet, SshPasswordClear,
        SshRepoList, SshRepoSave,
        SshGrantList, SshGrantCreate, SshGrantUpdate, SshGrantSetStatus,
        SshExecutionStart, SshExecutionWait, SshExecutionConfirm, SshExecutionCancel,
        SshExecutionGet, SshExecutionListPending,
        SshSettingsGet, SshSettingsSet,
    };
}

/// <summary>通道层稳定错误码（D3 §3.4：本契约新增的通道级码；继承码首 token 直出）。</summary>
public static class RpcErrorCodes
{
    public const string VersionMismatch = "VERSION_MISMATCH";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string HelloRequired = "HELLO_REQUIRED";
    public const string SubscriptionNotFound = "SUBSCRIPTION_NOT_FOUND";
    public const string FrameTooLarge = "FRAME_TOO_LARGE";
    public const string InvalidRequest = "INVALID_REQUEST";
    public const string ConfirmationRequired = "CONFIRMATION_REQUIRED";
    public const string OperationFailed = "OPERATION_FAILED";
    /// <summary>服务进程拉起失败且管道不可达（D-IPC-11 退出码 6 的客户端对应）。</summary>
    public const string ServiceUnavailable = "IPC_SERVICE_UNAVAILABLE";
}
