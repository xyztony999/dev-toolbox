using System.Text.Json;
using DevToolbox.Client.Core.Models;
using DevToolbox.Client.Core.Rpc;
using Xunit;

namespace DevToolbox.Client.Core.Tests;

/// <summary>
/// 检查更新增量 DTO（D3 §4.4.2b / §4.4.3）：camelCase 字段对齐、可空字段（含显式 null 与缺键）容忍、
/// 设置视图 autoCheckUpdates 缺省按开。
/// </summary>
public sealed class UpdateModelsTests
{
    [Fact]
    public void CheckUpdateResult_UpdateAvailable_ParsesAllFields()
    {
        const string json = """
            {
              "status": "updateAvailable",
              "currentVersion": "0.2.1",
              "latestVersion": "0.3.0",
              "releaseUrl": "https://github.com/xyztony999/dev-toolbox/releases/tag/v0.3.0",
              "publishedAt": "2026-12-25T08:00:00Z",
              "checkedAt": "2026-12-25T09:00:00Z",
              "fromCache": false,
              "message": null
            }
            """;
        var result = JsonSerializer.Deserialize<CheckUpdateResult>(json, RpcJson.Options);

        Assert.NotNull(result);
        Assert.Equal("updateAvailable", result!.Status);
        Assert.Equal("0.2.1", result.CurrentVersion);
        Assert.Equal("0.3.0", result.LatestVersion);
        Assert.Equal("https://github.com/xyztony999/dev-toolbox/releases/tag/v0.3.0", result.ReleaseUrl);
        Assert.Equal("2026-12-25T08:00:00Z", result.PublishedAt);
        Assert.Equal("2026-12-25T09:00:00Z", result.CheckedAt);
        Assert.False(result.FromCache);
        Assert.Null(result.Message);
    }

    [Fact]
    public void CheckUpdateResult_Failed_KeepsNullOptionals_AndMessage()
    {
        const string json = """
            {
              "status": "failed",
              "currentVersion": "0.2.1",
              "latestVersion": null,
              "releaseUrl": null,
              "publishedAt": null,
              "checkedAt": "2026-12-25T09:00:00Z",
              "fromCache": false,
              "message": "没能连上 GitHub，请检查网络后重试。"
            }
            """;
        var result = JsonSerializer.Deserialize<CheckUpdateResult>(json, RpcJson.Options);

        Assert.NotNull(result);
        Assert.Equal("failed", result!.Status);
        Assert.Null(result.LatestVersion);
        Assert.Null(result.ReleaseUrl);
        Assert.Null(result.PublishedAt);
        Assert.Equal("没能连上 GitHub，请检查网络后重试。", result.Message);
    }

    [Fact]
    public void CheckUpdateResult_MissingOptionalFields_DefaultNull()
    {
        // 表外形态兜底：缺键的可空字段不得抛异常，也不得猜「有更新」
        const string json = """{"status":"unknown","currentVersion":"0.0.0-dev","checkedAt":"2026-12-25T09:00:00Z"}""";
        var result = JsonSerializer.Deserialize<CheckUpdateResult>(json, RpcJson.Options);

        Assert.NotNull(result);
        Assert.Equal("unknown", result!.Status);
        Assert.Equal("0.0.0-dev", result.CurrentVersion);
        Assert.Null(result.LatestVersion);
        Assert.Null(result.ReleaseUrl);
        Assert.Null(result.PublishedAt);
        Assert.Null(result.Message);
        Assert.False(result.FromCache);
    }

    [Fact]
    public void ClientSettingsView_AutoCheckUpdates_MissingKeyDefaultsOn()
    {
        // 既有设置文件无该键：服务端视图按开下发/客户端缺省按开（D4 §12）
        const string json = """{"schema":1,"revision":3,"theme":"system","customAccent":null,"sourceProjects":[],"snapshots":[]}""";
        var view = JsonSerializer.Deserialize<ClientSettingsView>(json, RpcJson.Options);

        Assert.NotNull(view);
        Assert.True(view!.AutoCheckUpdates);
        Assert.Null(view.CustomAccent);
    }

    [Fact]
    public void ClientSettingsView_AutoCheckUpdates_FalseParses()
    {
        const string json = """{"schema":1,"revision":4,"theme":"dark","autoCheckUpdates":false}""";
        var view = JsonSerializer.Deserialize<ClientSettingsView>(json, RpcJson.Options);

        Assert.NotNull(view);
        Assert.False(view!.AutoCheckUpdates);
    }
}
