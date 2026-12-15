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
}
