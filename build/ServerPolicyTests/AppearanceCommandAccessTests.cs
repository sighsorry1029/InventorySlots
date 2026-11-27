#if INVENTORY_SLOTS
using System;
using System.Collections.Generic;
using System.Linq;
using InventorySlots;
using Splatform;
using UnityEngine;

public partial class ZRpc
{
    public readonly Dictionary<string, Delegate> Registered = new();
    public readonly TestSocket Socket = new();
    public bool Connected = true;
    public bool IsConnected() => Connected;
    public TestSocket GetSocket() => Socket;
    public void Register<T, U>(string name, Action<ZRpc, T, U> handler) => Registered[name] = handler;
}

public class TestSocket
{
    public string HostName = "untrusted-peer";
    public string GetHostName() => HostName;
}

public partial class ZNetPeer
{
    public long m_uid = 42;
    public bool IsReady() => m_uid != 0;
}

public partial class ZNet
{
    public readonly List<string> Admins = new();
    public readonly List<string> UnbanRequests = new();
    public void Unban(string text) => UnbanRequests.Add(text);
    public bool Dedicated;
    public static ConnectionStatus GetConnectionStatus() =>
        instance is { Connected: true } ? ConnectionStatus.Connected : ConnectionStatus.None;
    public bool IsDedicated() => Dedicated;
    public ZNetPeer? GetPeer(long uid) => Peer?.m_uid == uid ? Peer : null;
    public List<string> GetAdminList() => Admins;
    public bool IsAdmin(string hostName) => Admins.Contains(hostName);
}

public partial class Player
{
    public static Player? m_localPlayer;
}

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
}

namespace Splatform
{
    public static class PlatformManager { public static TestPlatform? DistributionPlatform = new(); }
    public class TestPlatform { public TestUser? LocalUser = new(); }
    public class TestUser { public PlatformUserID PlatformUserID = new("Steam", "12345"); }
    public readonly record struct PlatformUserID(string m_platform, string m_userID)
    {
        public bool IsValid => !string.IsNullOrEmpty(m_platform) && !string.IsNullOrEmpty(m_userID);
        public override string ToString() => m_platform + "_" + m_userID;
        public static PlatformUserID FilterPlatformUserID(PlatformUserID id) =>
            id.m_platform == "Steam" ? new("V", id.m_userID) : id;
    }
}

internal static class AppearanceCommandAccessTests
{
    private static int _checks;

    private static void Expect(bool condition, string message)
    {
        _checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static (ZNet Network, ZNetPeer Peer) Connect(bool host = false)
    {
        ZNetPeer peer = new() { m_server = !host };
        ZNet network = new() { Server = host, Connected = true, Peer = peer };
        ZNet.instance = network;
        InventorySlotsPlugin.RegisterServerSupport(network, peer);
        AppearanceCommandAccess.Register(network, peer);
        return (network, peer);
    }

    internal static void Run()
    {
        var player = Player.m_localPlayer = new Player();
        var (host, _) = Connect(host: true);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Allowed, "Local host has access");
        Expect(AppearanceCommandAccess.Check(new Player()) != AppearanceCommandPermission.Allowed, "Command cannot grant another player access");
        host.Dedicated = true;
        Expect(AppearanceCommandAccess.Check(player) != AppearanceCommandPermission.Allowed, "No local host privilege on a dedicated server");
        var (vanilla, server) = Connect();
        Expect(AppearanceCommandAccess.Check(player) != AppearanceCommandPermission.Allowed, "Joining a vanilla server requires its own admin snapshot");
        foreach (string id in new[] { "12345", "Steam_12345", "V_12345" })
        {
            vanilla.Admins.Clear();
            vanilla.Admins.Add(id);
            AppearanceCommandAccess.RecordAdminList(vanilla, server.m_rpc);
            Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Allowed, $"Current server allowed the Steam ID {id}");
        }
        var platform = PlatformManager.DistributionPlatform!;
        PlatformManager.DistributionPlatform = null;
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Denied, "Missing local platform identity cannot be authorized");
        PlatformManager.DistributionPlatform = platform;
        var steamUser = platform.LocalUser!;
        platform.LocalUser = new TestUser { PlatformUserID = new("Xbox", "12345") };
        vanilla.Admins.Clear();
        vanilla.Admins.Add("12345");
        AppearanceCommandAccess.RecordAdminList(vanilla, server.m_rpc);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Denied, "Bare Steam ID must not match the same numeric ID on a different platform");
        platform.LocalUser = steamUser;
        vanilla.Admins.Clear();
        AppearanceCommandAccess.RecordAdminList(vanilla, server.m_rpc);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Denied, "Current server can revoke a vanilla permission");
        var (newServer, newPeer) = Connect();
        vanilla.Admins.Add("12345");
        AppearanceCommandAccess.RecordAdminList(vanilla, server.m_rpc);
        Expect(AppearanceCommandAccess.Check(player) != AppearanceCommandPermission.Allowed, "Late packet from prior world cannot authorize a new connection");
        newServer.Admins.Add("12345");
        AppearanceCommandAccess.RecordAdminList(newServer, server.m_rpc);
        Expect(AppearanceCommandAccess.Check(player) != AppearanceCommandPermission.Allowed, "Cannot pass the old RPC as the new server");
        AppearanceCommandAccess.RecordAdminList(newServer, newPeer.m_rpc);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Allowed, "Current connection has its own confirmation");
        Expect(newPeer.m_rpc.Sent.All(m => m.Name.EndsWith(".ServerSupportVersion", StringComparison.Ordinal)), "Vanilla permission uses no moderation RPC");

        const string query = InventorySlotsPlugin.ModGUID + ".AppearanceAdminQuery";
        const string status = InventorySlotsPlugin.ModGUID + ".AppearanceAdminStatus";
        var rpc = newPeer.m_rpc;
        var receive = (Action<ZRpc, int, bool>)rpc.Registered[status];
        receive(rpc, 0, true);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Pending, "Announcement cannot grant access and supersedes a positive vanilla snapshot");
        int requestId = (int)rpc.Sent.Last().Arguments.Single();
        Expect(rpc.Sent.Last().Name == query && requestId > 0, "Client sends only request ID on first check");
        int sent = rpc.Sent.Count;
        receive(rpc, requestId + 1, true);
        receive(server.m_rpc, requestId, true);
        AppearanceCommandAccess.RecordAdminList(newServer, rpc);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Pending && rpc.Sent.Count == sent,
            "Wrong ID, wrong RPC, late vanilla snapshot, and retries cannot grant access or duplicate a pending request");
        receive(rpc, requestId, true);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Allowed, "Matching server approval allows the command");
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Pending, "A second command requires fresh approval");
        int next = (int)rpc.Sent.Last().Arguments.Single();
        receive(rpc, requestId, true);
        receive(rpc, next, false);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Denied, "Server denial overrides a positive vanilla snapshot and an old approval");
        AppearanceCommandAccess.Check(player);
        int expiring = (int)rpc.Sent.Last().Arguments.Single();
        Time.realtimeSinceStartup += 30;
        receive(rpc, expiring, true);
        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Pending &&
            (int)rpc.Sent.Last().Arguments.Single() != expiring, "Timeout ignores late approval and starts a fresh request");
        int pending = (int)rpc.Sent.Last().Arguments.Single();
        var nextPlayer = Player.m_localPlayer = new Player();
        receive(rpc, pending, true);
        Expect(AppearanceCommandAccess.Check(nextPlayer) == AppearanceCommandPermission.Pending,
            "Changing characters cannot inherit a pending authorization");
        int nextPlayerRequest = (int)rpc.Sent.Last().Arguments.Single();
        rpc.Connected = false;
        receive(rpc, nextPlayerRequest, true);
        Expect(AppearanceCommandAccess.Check(nextPlayer) == AppearanceCommandPermission.Denied, "Disconnected peer cannot authorize changes");
        var (_, replacementPeer) = Connect();
        rpc.Connected = true;
        receive(rpc, nextPlayerRequest, true);
        Expect(AppearanceCommandAccess.Check(nextPlayer) == AppearanceCommandPermission.Pending &&
            replacementPeer.m_rpc.Sent.Count == 1, "Old peer's reply cannot authorize the replacement connection");

        var (authority, client) = Connect(host: true);
        var answer = (Action<ZRpc, int>)client.m_rpc.Registered[query];
        Expect(client.m_rpc.Sent.Last() is { Name: status, Arguments: [0, false] }, "Server announces query support without granting an initial approval");
        authority.Admins.Add(client.m_rpc.GetSocket().GetHostName());
        answer(client.m_rpc, 7);
        Expect(client.m_rpc.Sent.Last() is { Name: status, Arguments: [7, true] }, "Server checks the authenticated socket's admin status");
        authority.Admins.Clear();
        answer(client.m_rpc, 8);
        Expect(client.m_rpc.Sent.Last() is { Name: status, Arguments: [8, false] }, "Server rechecks revocation on the next request");
        int replies = client.m_rpc.Sent.Count;
        answer(replacementPeer.m_rpc, 9);
        answer(client.m_rpc, 0);
        authority.Peer = null;
        answer(client.m_rpc, 10);
        Expect(client.m_rpc.Sent.Count == replies, "Server ignores wrong peer, reserved ID, and disconnected requester");
        CheckClickedActions();
        CheckCodexBrowsing();
        InventorySlotsPlugin.TestCodexCheats();
        Console.WriteLine($"PASS: {_checks} appearance command access checks");
    }

    private static void CheckCodexBrowsing()
    {
        var player = Player.m_localPlayer = new Player();
        var (host, _) = Connect(host: true);
        bool Admin() => AppearanceCommandAccess.HasCodexAdminAccess(Player.m_localPlayer!);
        Expect(Admin() && !AppearanceCommandAccess.HasCodexAdminAccess(new Player()), "A playing host may browse on its own character");
        host.Dedicated = true;
        Expect(!Admin(), "A dedicated server has no local browsing privilege");

        var (network, peer) = Connect();
        var rpc = peer.m_rpc;
        int sent = rpc.Sent.Count;
        Expect(!Admin(), "A client without an admin snapshot uses the discovery filter");
        network.Admins.Add("12345");
        AppearanceCommandAccess.RecordAdminList(network, rpc);
        Expect(Admin() && Admin(), "Repeated browsing reads may use the current vanilla admin list");
        network.Admins.Clear();
        AppearanceCommandAccess.RecordAdminList(network, rpc);
        Expect(!Admin() && rpc.Sent.Count == sent && network.UnbanRequests.Count == 0,
            "Vanilla admin revocation takes effect without a moderation probe");

        const string query = InventorySlotsPlugin.ModGUID + ".AppearanceAdminQuery";
        const string status = InventorySlotsPlugin.ModGUID + ".AppearanceAdminStatus";
        var receive = (Action<ZRpc, int, bool>)rpc.Registered[status];
        int LatestQuery() => (int)rpc.Sent.Last(m => m.Name == query).Arguments.Single();
        receive(rpc, 0, false);
        Expect(!Admin() && !Admin() && rpc.Sent.Count == sent + 1, "The Codex sends one query while its first decision is pending");
        int first = LatestQuery();
        receive(rpc, first, true);
        Expect(Admin() && Admin() && rpc.Sent.Count == sent + 1, "A browsing approval survives repeated reads");

        Expect(AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Pending,
            "Browsing approval cannot authorize an appearance command");
        int command = LatestQuery();
        bool? granted = null;
        AppearanceCommandAccess.RequestAction(player, allowed => granted = allowed);
        int click = LatestQuery();
        receive(rpc, click, false);
        receive(rpc, command, true);
        Expect(first != command && command != click && granted == false &&
            AppearanceCommandAccess.Check(player) == AppearanceCommandPermission.Allowed && Admin(),
            "Click and command decisions cannot consume or overwrite a browsing approval");

        Time.realtimeSinceStartup += 6;
        sent = rpc.Sent.Count;
        Expect(Admin() && Admin() && rpc.Sent.Count == sent + 1, "An approved browser remains usable during a single renewal");
        int renewal = LatestQuery();
        receive(rpc, first, true);
        receive(rpc, renewal, false);
        receive(rpc, first, true);
        receive(rpc, renewal, true);
        Expect(!Admin() && !Admin() && rpc.Sent.Count == sent + 1,
            "Revocation is stable and a stale or repeated approval cannot restore it");

        Time.realtimeSinceStartup += 6;
        Expect(!Admin(), "Denied browsing stays filtered while renewing");
        int next = LatestQuery();
        receive(rpc, next, true);
        Expect(Admin(), "A fresh approval enables browsing again");
        Time.realtimeSinceStartup += 6;
        Expect(Admin(), "A valid approval covers an outstanding renewal");
        int delayed = LatestQuery();
        Time.realtimeSinceStartup += 11;
        receive(rpc, delayed, true);
        Expect(!Admin(), "Losing both the approval and the renewal to timeout restores filtering");
        int expired = LatestQuery();
        var replacement = Player.m_localPlayer = new Player();
        Expect(!AppearanceCommandAccess.HasCodexAdminAccess(player) && !Admin(), "A replacement player requires a new browsing decision");
        int replacementQuery = LatestQuery();
        receive(rpc, expired, true);
        Expect(expired != replacementQuery && !Admin(), "A late response cannot authorize a different character");
        receive(rpc, replacementQuery, true);
        Expect(AppearanceCommandAccess.HasCodexAdminAccess(replacement), "The replacement player's own decision applies");
        Connect();
        receive(rpc, replacementQuery, true);
        Expect(!Admin(), "An old peer cannot enable browsing on a different connection");
    }

    private static void CheckClickedActions()
    {
        var player = Player.m_localPlayer = new Player();
        var results = new List<bool>();
        var (host, _) = Connect(host: true);
        AppearanceCommandAccess.RequestAction(player, results.Add);
        host.Dedicated = true;
        AppearanceCommandAccess.RequestAction(player, results.Add);
        Expect(results.SequenceEqual(new[] { true, false }), "Only a playing host may grant locally");
        results.Clear();

        var (network, peer) = Connect();
        AppearanceCommandAccess.RequestAction(player, results.Add);
        AppearanceCommandAccess.RequestAction(player, results.Add);
        var probes = network.UnbanRequests;
        Expect(probes.Count == 2 && probes[0] != probes[1] && results.Count == 0,
            "Each vanilla-server click waits for a new, independent nonce");
        string proof = "Unbanning user " + probes[0];
        Expect(!AppearanceCommandAccess.HandleActionPrint(network, new ZRpc(), proof) &&
            !AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, proof + "x") && results.Count == 0,
            "A stray RPC or unrelated remote print cannot approve a click");
        Expect(AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, proof) &&
            !AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, proof) && results.SequenceEqual(new[] { true }),
            "A matching proof grants precisely one click");
        AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "You are not admin");
        Expect(results.SequenceEqual(new[] { true, false }) &&
            !AppearanceCommandAccess.HandleActionPrint(network, peer.m_rpc, "Unbanning user " + probes[1]),
            "Vanilla denial cancels the remaining action");

        var rpc = peer.m_rpc;
        var status = (Action<ZRpc, int, bool>)rpc.Registered[InventorySlotsPlugin.ModGUID + ".AppearanceAdminStatus"];
        status(rpc, 0, false);
        results.Clear();
        AppearanceCommandAccess.RequestAction(player, results.Add);
        int first = (int)rpc.Sent.Last().Arguments.Single();
        AppearanceCommandAccess.RequestAction(player, results.Add);
        int second = (int)rpc.Sent.Last().Arguments.Single();
        status(rpc, second, true);
        status(rpc, second, true);
        status(rpc, first, false);
        Expect(first != second && probes.Count == 2 && results.SequenceEqual(new[] { true, false }),
            "A modded server uses its admin RPC and resolves out-of-order approvals and denials exactly once");
        results.Clear();
        AppearanceCommandAccess.RequestAction(player, results.Add);
        int stale = (int)rpc.Sent.Last().Arguments.Single();
        Time.realtimeSinceStartup += 11;
        status(rpc, stale, true);
        AppearanceCommandAccess.RequestAction(player, results.Add);
        stale = (int)rpc.Sent.Last().Arguments.Single();
        Player.m_localPlayer = new Player();
        status(rpc, stale, true);
        Expect(results.Count == 0, "Expired clicks and another character's clicks cannot execute");
    }
}
#endif
