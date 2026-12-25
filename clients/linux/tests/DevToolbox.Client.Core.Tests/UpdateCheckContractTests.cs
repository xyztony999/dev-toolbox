using System.Text.Json;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>
/// 检查更新增量（D3 v1.2）契约对齐：app.checkUpdate / settings.setUpdateCheck 方法常量在
/// Op.All 中的域内位置（前 75 个 client-framework、其后 26 个 ssh-access；session.open 仍是
/// client-framework 段末位）、结果 DTO 反序列化（含 null 字段）、设置视图 autoCheckUpdates 缺省值。
/// 回环部分仍是客户端协议层本地验证，不代表对真实 Go 服务的联测。
/// </summary>
public sealed class UpdateCheckContractTests
{
    [Fact]
    public void Op_All_First75ClientFramework_Then26Ssh()
    {
        Assert.Equal(101, Op.All.Count);
        // client-framework 段末位仍是 session.open，ssh 段紧随其后
        Assert.Equal(Op.SessionOpen, Op.All[74]);
        Assert.Equal(Op.SshSettingsGet, Op.All[75]);
        Assert.Equal(Op.SshExecutionListPending, Op.All[100]);
        // 前 75 个无 ssh.*，其后 26 个全是 ssh.*
        Assert.All(Op.All.Take(75), m => Assert.False(m.StartsWith("ssh.", StringComparison.Ordinal)));
        Assert.All(Op.All.Skip(75), m => Assert.True(m.StartsWith("ssh.", StringComparison.Ordinal)));
    }

    [Fact]
    public void NewMethods_AreInsideTheirDomainSegments()
    {
        // settings.setUpdateCheck 在 settings 域段内（settings.get 之后、project 域之前）
        int settingsGet = IndexOf(Op.SettingsGet);
        int setUpdateCheck = IndexOf(Op.SettingsSetUpdateCheck);
        int projectList = IndexOf(Op.ProjectList);
        Assert.True(settingsGet < setUpdateCheck && setUpdateCheck < projectList);

        // app.checkUpdate 在 app 域段内（app.open 之后、runtime 域之前）
        int appOpen = IndexOf(Op.AppOpen);
        int checkUpdate = IndexOf(Op.AppCheckUpdate);
        int runtime = IndexOf(Op.RuntimeGetUserState);
        Assert.True(appOpen < checkUpdate && checkUpdate < runtime);

        // 常量与 D3 §4.4.1 契约名逐字一致（零改名）
        Assert.Equal("app.checkUpdate", Op.AppCheckUpdate);
        Assert.Equal("settings.setUpdateCheck", Op.SettingsSetUpdateCheck);
    }

    private static int IndexOf(string method)
    {
        for (int i = 0; i < Op.All.Count; i++)
        {
            if (Op.All[i] == method)
            {
                return i;
            }
        }
        return -1;
    }

    [Fact]
    public void CheckUpdateResult_DeserializesAllFields()
    {
        const string json = """
            {
              "status": "updateAvailable",
              "currentVersion": "0.2.1",
              "latestVersion": "0.2.2",
              "releaseUrl": "https://github.com/xyztony999/dev-toolbox/releases/tag/v0.2.2",
              "publishedAt": "2026-12-24T18:00:00Z",
              "checkedAt": "2026-12-25T09:30:00Z",
              "fromCache": true,
              "message": null
            }
            """;
        var result = JsonSerializer.Deserialize<CheckUpdateResult>(json, RpcJson.Options);

        Assert.NotNull(result);
        Assert.Equal(UpdateCheckStatus.UpdateAvailable, result!.Status);
        Assert.Equal("0.2.1", result.CurrentVersion);
        Assert.Equal("0.2.2", result.LatestVersion);
        Assert.Equal("https://github.com/xyztony999/dev-toolbox/releases/tag/v0.2.2", result.ReleaseUrl);
        Assert.Equal("2026-12-24T18:00:00Z", result.PublishedAt);
        Assert.Equal("2026-12-25T09:30:00Z", result.CheckedAt);
        Assert.True(result.FromCache);
        Assert.Null(result.Message);
    }

    [Fact]
    public void CheckUpdateResult_NullFields_OnFailedResult()
    {
        // failed / unknown：latestVersion / releaseUrl / publishedAt 可为 null，message 必有值
        const string json = """
            {
              "status": "failed",
              "currentVersion": "0.2.1",
              "latestVersion": null,
              "releaseUrl": null,
              "publishedAt": null,
              "checkedAt": "2026-12-25T09:30:00Z",
              "fromCache": false,
              "message": "没能连上 GitHub，请检查网络后重试。"
            }
            """;
        var result = JsonSerializer.Deserialize<CheckUpdateResult>(json, RpcJson.Options);

        Assert.NotNull(result);
        Assert.Equal(UpdateCheckStatus.Failed, result!.Status);
        Assert.Null(result.LatestVersion);
        Assert.Null(result.ReleaseUrl);
        Assert.Null(result.PublishedAt);
        Assert.False(result.FromCache);
        Assert.Equal("没能连上 GitHub，请检查网络后重试。", result.Message);
    }

    [Fact]
    public void ClientSettingsView_AutoCheckUpdates_DefaultsTrue_AndReadsWireName()
    {
        // 既有设置文件无 autoCheckUpdates 键 → 缺省按开
        var missing = JsonSerializer.Deserialize<ClientSettingsView>("{}", RpcJson.Options);
        Assert.NotNull(missing);
        Assert.True(missing!.AutoCheckUpdates);

        const string json = """{ "schema": 1, "revision": 7, "theme": "system", "autoCheckUpdates": false }""";
        var view = JsonSerializer.Deserialize<ClientSettingsView>(json, RpcJson.Options);
        Assert.NotNull(view);
        Assert.False(view!.AutoCheckUpdates);
        Assert.Equal(7UL, view.Revision);
    }

    [Fact]
    public async Task AppCheckUpdate_ParamsCamelCase_TypedResultOverLoopback()
    {
        var service = new MockGoService(TestPipes.Next());
        service.Start();
        await using (service)
        {
            string? sawTrigger = null;
            service.Handler = (method, p) =>
            {
                if (method != Op.AppCheckUpdate)
                {
                    return null;
                }
                sawTrigger = p.TryGetProperty("trigger", out var t) ? t.GetString() : null;
                return new
                {
                    status = "updateAvailable",
                    currentVersion = "0.2.1",
                    latestVersion = "0.2.2",
                    releaseUrl = "https://github.com/xyztony999/dev-toolbox/releases/tag/v0.2.2",
                    publishedAt = "2026-12-24T18:00:00Z",
                    checkedAt = "2026-12-25T09:30:00Z",
                    fromCache = false,
                    message = (string?)null,
                };
            };

            await using var client = new DevToolboxRpcClient(new RpcClientOptions
            {
                PipeName = service.PipeName,
                ClientKind = "client",
                ClientVersion = "0.2.0",
                ConnectTimeout = TimeSpan.FromSeconds(3),
            });
            await client.ConnectAsync();

            var result = await client.InvokeAsync<CheckUpdateResult>(Op.AppCheckUpdate, new { trigger = UpdateCheckTrigger.Manual });

            Assert.Equal(UpdateCheckTrigger.Manual, sawTrigger);
            Assert.NotNull(result);
            Assert.Equal(UpdateCheckStatus.UpdateAvailable, result!.Status);
            Assert.Equal("0.2.2", result.LatestVersion);
            Assert.False(result.FromCache);
        }
    }
}
