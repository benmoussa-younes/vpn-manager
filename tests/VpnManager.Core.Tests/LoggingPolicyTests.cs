// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Diagnostics;
using Core.Results;
using VpnManager.Core.Model;
using VpnManager.Core.Presentation;
using VpnManager.Core.Services;
using VpnManager.Core.Tests.Fakes;

namespace VpnManager.Core.Tests;

/// <summary>The presenter decides the log level; the view only displays the result.</summary>
public sealed class LoggingPolicyTests
{
    [Fact]
    public async Task An_expected_list_failure_is_logged_as_a_warning()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        store.Files["wg0"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the interfaces could not be read"),
        };
        var service = new TunnelService(store, runtime, TunnelScope.User);
        var logger = new FakeApplicationLogger();
        var presenter = new TunnelListPresenter(view, service, logger: logger);

        await presenter.RefreshAsync();

        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("tunnel.refresh failed: config.list", StringComparison.Ordinal));
        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("the profile list could not be read", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_expected_list_failure_is_journaled()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore
        {
            ListError = new CoreError("config.list", "the profile list could not be read"),
        };
        store.Files["wg0"] = TestData.SampleConfigText;
        var runtime = new FakeWireGuardRuntimeInspector
        {
            NamesError = new CoreError("wg.list", "the interfaces could not be read"),
        };
        var service = new TunnelService(store, runtime, TunnelScope.User);
        var journal = new FakeOperationJournal();
        var presenter = new TunnelListPresenter(view, service, journal: journal);

        await presenter.RefreshAsync();

        Assert.Contains(
            journal.Entries,
            entry => entry.Operation == "tunnel.refresh" && entry.Message == "failed: config.list");
    }

    [Fact]
    public async Task An_unexpected_refresh_failure_is_logged_as_an_error()
    {
        var view = new FakeTunnelView();
        var store = new FakeWireGuardConfigStore { ThrowOnList = true };
        var service = new TunnelService(store, new FakeWireGuardRuntimeInspector(), TunnelScope.User);
        var logger = new FakeApplicationLogger();
        var presenter = new TunnelListPresenter(view, service, logger: logger);

        view.RequestRefresh();
        await presenter.PendingOperation!;

        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task An_unexpected_key_generation_failure_is_logged_as_a_warning()
    {
        var view = new FakeTunnelView();
        var runtime = new FakeWireGuardRuntimeInspector
        {
            GenerateError = new CoreError("wg.generate", "the key could not be generated"),
        };
        var store = new FakeWireGuardConfigStore();
        store.Files["wg0"] = TestData.SampleConfigText;
        var service = new TunnelService(store, runtime, TunnelScope.User);
        var logger = new FakeApplicationLogger();
        var presenter = new TunnelListPresenter(view, service, logger: logger);

        view.RequestCreate();
        view.RequestKeyPair();
        await presenter.PendingOperation!;

        Assert.Contains(
            logger.Entries,
            entry => entry.Level == LogLevel.Warning
                && entry.Message.Contains("tunnel.generate failed: wg.generate", StringComparison.Ordinal));
    }
}
