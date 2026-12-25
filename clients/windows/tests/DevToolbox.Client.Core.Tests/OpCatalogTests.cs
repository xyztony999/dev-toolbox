using DevToolbox.Client.Core.Rpc;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>方法表：既有方法名保持原样，ssh.* 只追加在末尾。</summary>
public sealed class OpCatalogTests
{
    [Fact]
    public void All_KeepsExistingMethods_AndAppendsSsh()
    {
        string[] ssh =
        {
            Op.SshKeyList, Op.SshKeyPublic, Op.SshKeyGenerate, Op.SshKeyImport, Op.SshKeySetStatus,
            Op.SshHostList, Op.SshHostGet, Op.SshHostSave, Op.SshHostSetStatus, Op.SshHostProbe,
            Op.SshPasswordSet, Op.SshPasswordClear,
            Op.SshRepoList, Op.SshRepoSave,
            Op.SshGrantList, Op.SshGrantCreate, Op.SshGrantUpdate, Op.SshGrantSetStatus,
            Op.SshExecutionStart, Op.SshExecutionWait, Op.SshExecutionConfirm, Op.SshExecutionCancel,
            Op.SshExecutionGet, Op.SshExecutionListPending,
            Op.SshSettingsGet, Op.SshSettingsSet,
        };

        Assert.Equal(26, ssh.Length);
        Assert.Equal(ssh, Op.All.Skip(Op.All.Count - ssh.Length).ToArray());
        Assert.Equal(Op.SessionOpen, Op.All[Op.All.Count - ssh.Length - 1]);
        Assert.DoesNotContain(Op.All.Take(Op.All.Count - ssh.Length), name => name.StartsWith("ssh.", StringComparison.Ordinal));
        Assert.Equal("service.hello", Op.All[0]);
        Assert.Equal("git.keyExport", Op.GitKeyExport);
        Assert.DoesNotContain(Op.EventSshConfirm, Op.All);
        Assert.Equal("event.sshConfirm", Op.EventSshConfirm);
        Assert.Contains(Op.SshExecutionStart, Op.All);
        Assert.Contains(Op.SshExecutionWait, Op.All);
    }

    [Fact]
    public void All_InsertsUpdateCheckMethods_ByDomain_BeforeSshBlock()
    {
        // v1.2 检查更新增量：client-framework 段 73→75（+2），ssh.* 仍 26 个追加在末尾
        Assert.Equal(101, Op.All.Count);
        Assert.Equal(75, Op.All.Count - 26);

        // settings.setUpdateCheck 按域插在 settings 段末尾（importSnapshot 之后、project.list 之前）
        Assert.Equal(11, IndexOf(Op.SettingsSetUpdateCheck));
        Assert.Equal(IndexOf(Op.SettingsImportSnapshot) + 1, IndexOf(Op.SettingsSetUpdateCheck));
        Assert.Equal(IndexOf(Op.SettingsSetUpdateCheck) + 1, IndexOf(Op.ProjectList));

        // app.checkUpdate 按域插在 app 段末尾（app.open 之后、runtime.getUserState 之前）
        Assert.Equal(21, IndexOf(Op.AppCheckUpdate));
        Assert.Equal(IndexOf(Op.AppOpen) + 1, IndexOf(Op.AppCheckUpdate));
        Assert.Equal(IndexOf(Op.AppCheckUpdate) + 1, IndexOf(Op.RuntimeGetUserState));

        // session.open 仍是 client-framework 段最后一个（紧邻 ssh 块）
        Assert.Equal(Op.All.Count - 26 - 1, IndexOf(Op.SessionOpen));
        Assert.Equal("settings.setUpdateCheck", Op.SettingsSetUpdateCheck);
        Assert.Equal("app.checkUpdate", Op.AppCheckUpdate);
    }

    private static int IndexOf(string method)
    {
        for (var i = 0; i < Op.All.Count; i++)
        {
            if (Op.All[i] == method)
            {
                return i;
            }
        }
        return -1;
    }
}
