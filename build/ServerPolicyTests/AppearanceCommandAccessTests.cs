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
    public bool Dedicated;
    public static ConnectionStatus GetConnectionStatus() =>
        instance is { Connected: true } ? ConnectionStatus.Connected : ConnectionStatus.None;
    public bool IsDedicated() => Dedicated;
    public ZNetPeer? GetPeer(long uid) => Peer?.m_uid == uid ? Peer : null;
    public List<string> GetAdminList() => Admins;
    public bool IsAdmin(string hostName) => Admins.Contains(hostName);
}

public class Player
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
        Console.WriteLine($"PASS: {_checks} appearance command access checks");
    }
}
#endif
