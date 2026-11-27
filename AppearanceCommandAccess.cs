using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Splatform;
using UnityEngine;

namespace InventorySlots;

internal enum AppearanceCommandPermission { Denied, Pending, Allowed }

internal static class AppearanceCommandAccess
{
    private const string QueryRpc = InventorySlotsPlugin.ModGUID + ".AppearanceAdminQuery";
    private const string StatusRpc = InventorySlotsPlugin.ModGUID + ".AppearanceAdminStatus";
    private const float ReplyLifetime = 10f;
    private static readonly ConditionalWeakTable<ZNetPeer, ClientSession> Clients = new();

    private sealed class ClientSession
    {
        internal readonly ZNet Network;
        internal HashSet<string>? VanillaAdmins;
        internal bool SupportsQuery;
        internal int Sequence;
        internal readonly List<(int Id, string? Probe, Player Player, float Deadline, Action<bool> Reply)> Actions = new();
        internal Player? Requester;
        internal int RequestId;
        internal float Expires;
        internal AppearanceCommandPermission Verdict;
        internal Player? CodexPlayer;
        internal int CodexRequestId;
        internal float NextCodexQuery;
        internal float CodexAllowedUntil;

        internal ClientSession(ZNet network) => Network = network;
        internal int NextId() => Sequence = Sequence == int.MaxValue ? 1 : Sequence + 1;
    }

    internal static void Register(ZNet network, ZNetPeer peer)
    {
        if (network.IsServer())
        {
            peer.m_rpc.Register<int>(QueryRpc, (rpc, requestId) =>
            {
                if (requestId <= 0 || !ReferenceEquals(network, ZNet.instance) || !peer.IsReady() ||
                    !ReferenceEquals(rpc, peer.m_rpc) || !rpc.IsConnected() || !ReferenceEquals(network.GetPeer(peer.m_uid), peer)) return;

                bool allowed = network.IsAdmin(rpc.GetSocket().GetHostName());
                rpc.Invoke(StatusRpc, requestId, allowed);
            });
            // Advertise this RPC before the login admin list. Request zero never grants permission.
            peer.m_rpc.Invoke(StatusRpc, 0, false);
            return;
        }

        if (!peer.m_server) return;
        var session = Clients.GetValue(peer, _ => new ClientSession(network));
        peer.m_rpc.Register<int, bool>(StatusRpc, (rpc, requestId, allowed) =>
        {
            if (!ReferenceEquals(network, ZNet.instance) || !ReferenceEquals(peer.m_rpc, rpc) || !rpc.IsConnected()) return;
            if (requestId == 0)
            {
                session.SupportsQuery = true;
                return;
            }
            if (session.SupportsQuery && peer.IsReady() && ReferenceEquals(network.GetServerPeer(), peer))
            {
                if (requestId == session.CodexRequestId)
                {
                    session.CodexRequestId = 0;
                    float now = Time.realtimeSinceStartup;
                    if (ReferenceEquals(session.CodexPlayer, Player.m_localPlayer) && now < session.NextCodexQuery)
                    {
                        session.CodexAllowedUntil = allowed ? now + ReplyLifetime : 0f;
                        session.NextCodexQuery = now + ReplyLifetime * 0.5f;
                    }
                    return;
                }
                int index = session.Actions.FindIndex(action => action.Id == requestId && action.Probe == null);
                if (index >= 0)
                {
                    CompleteAction(session, index, allowed);
                    return;
                }
            }
            if (!session.SupportsQuery || requestId != session.RequestId || session.Requester == null ||
                !ReferenceEquals(session.Requester, Player.m_localPlayer) || !ReferenceEquals(network.GetServerPeer(), peer) ||
                session.Verdict != AppearanceCommandPermission.Pending || Time.realtimeSinceStartup >= session.Expires) return;

            session.Verdict = allowed ? AppearanceCommandPermission.Allowed : AppearanceCommandPermission.Denied;
        });
    }

    internal static void RecordAdminList(ZNet network, ZRpc rpc)
    {
        if (network.IsServer() || !ReferenceEquals(network, ZNet.instance)) return;
        ZNetPeer? peer = network.GetServerPeer();
        if (peer == null || !peer.m_server || !ReferenceEquals(peer.m_rpc, rpc) || !rpc.IsConnected() ||
            !Clients.TryGetValue(peer, out var session) || !ReferenceEquals(session.Network, network) || session.SupportsQuery) return;
        session.VanillaAdmins = new HashSet<string>(network.GetAdminList(), StringComparer.Ordinal);
    }

    internal static AppearanceCommandPermission Check(Player player) => Check(player, forCodex: false);

    internal static bool HasCodexAdminAccess(Player player) => Check(player, forCodex: true) == AppearanceCommandPermission.Allowed;

    private static AppearanceCommandPermission Check(Player player, bool forCodex)
    {
        ZNet? network = ZNet.instance;
        if (network == null || player == null || !ReferenceEquals(player, Player.m_localPlayer) ||
            ZNet.GetConnectionStatus() != ZNet.ConnectionStatus.Connected) return AppearanceCommandPermission.Denied;
        if (network.IsServer())
            return network.IsDedicated() ? AppearanceCommandPermission.Denied : AppearanceCommandPermission.Allowed;

        ZNetPeer? peer = network.GetServerPeer();
        if (peer == null || !peer.m_server || !peer.IsReady() || !peer.m_rpc.IsConnected() ||
            !Clients.TryGetValue(peer, out var session) || !ReferenceEquals(session.Network, network)) return AppearanceCommandPermission.Denied;
        if (!session.SupportsQuery)
        {
            if (session.VanillaAdmins == null) return AppearanceCommandPermission.Pending;
            PlatformUserID id = PlatformManager.DistributionPlatform?.LocalUser?.PlatformUserID ?? default;
            // Match the full, bare Steam and display-ID forms accepted by vanilla ZNet.ListContainsId.
            bool allowed = id.IsValid && (session.VanillaAdmins.Contains(id.ToString()) ||
                (id.m_platform == "Steam" && session.VanillaAdmins.Contains(id.m_userID)) ||
                session.VanillaAdmins.Contains(PlatformUserID.FilterPlatformUserID(id).ToString()));
            return allowed ? AppearanceCommandPermission.Allowed : AppearanceCommandPermission.Denied;
        }

        float now = Time.realtimeSinceStartup;
        if (forCodex)
        {
            if (!ReferenceEquals(session.CodexPlayer, player))
            {
                session.CodexPlayer = player;
                session.CodexAllowedUntil = 0f;
                session.NextCodexQuery = 0f;
            }
            // Renew the browse verdict before expiry; commands still require their own confirmation.
            if (now >= session.NextCodexQuery)
            {
                session.CodexRequestId = session.NextId();
                session.NextCodexQuery = now + ReplyLifetime;
                peer.m_rpc.Invoke(QueryRpc, session.CodexRequestId);
            }
            return now < session.CodexAllowedUntil ? AppearanceCommandPermission.Allowed : AppearanceCommandPermission.Denied;
        }

        if (ReferenceEquals(session.Requester, player) && now < session.Expires)
        {
            var result = session.Verdict;
            if (result != AppearanceCommandPermission.Pending) session.Requester = null;
            return result;
        }

        session.Requester = player;
        session.RequestId = session.NextId();
        session.Expires = now + ReplyLifetime;
        session.Verdict = AppearanceCommandPermission.Pending;
        peer.m_rpc.Invoke(QueryRpc, session.RequestId);
        return AppearanceCommandPermission.Pending;
    }

    // Codex grants use a fresh server decision for each click, including on vanilla servers.
    internal static void RequestAction(Player player, Action<bool> reply)
    {
        ZNet? network = ZNet.instance;
        if (network == null || player == null || !ReferenceEquals(player, Player.m_localPlayer) ||
            ZNet.GetConnectionStatus() != ZNet.ConnectionStatus.Connected)
        {
            reply(false);
            return;
        }
        if (network.IsServer())
        {
            reply(!network.IsDedicated());
            return;
        }
        var peer = network.GetServerPeer();
        if (peer == null || !peer.m_server || !peer.IsReady() || !peer.m_rpc.IsConnected() ||
            !Clients.TryGetValue(peer, out var session) || !ReferenceEquals(session.Network, network))
        {
            reply(false);
            return;
        }
        float now = Time.realtimeSinceStartup;
        session.Actions.RemoveAll(action => now >= action.Deadline || !ReferenceEquals(action.Player, player));
        int id = session.NextId();
        string? probe = session.SupportsQuery ? null : "inventoryslots_admintest_" + Guid.NewGuid().ToString("N");
        session.Actions.Add((id, probe, player, now + ReplyLifetime, reply));
        if (probe == null) peer.m_rpc.Invoke(QueryRpc, id);
        // As in AdminQoL, vanilla checks the sender before echoing this exact nonce.
        // SyncedList.Remove only writes when the supplied string was on the ban list.
        else network.Unban(probe);
    }

    internal static bool HandleActionPrint(ZNet network, ZRpc rpc, string text)
    {
        if (network.IsServer() || !ReferenceEquals(network, ZNet.instance)) return false;
        var peer = network.GetServerPeer();
        if (peer == null || !peer.m_server || !peer.IsReady() || !ReferenceEquals(peer.m_rpc, rpc) || !rpc.IsConnected() ||
            !Clients.TryGetValue(peer, out var session) || !ReferenceEquals(session.Network, network)) return false;

        const string successPrefix = "Unbanning user ";
        if (text.StartsWith(successPrefix + "inventoryslots_admintest_", StringComparison.Ordinal))
        {
            string nonce = text.Substring(successPrefix.Length);
            int index = session.Actions.FindIndex(action => action.Probe == nonce);
            if (index < 0) return false;
            CompleteAction(session, index, true);
            return true;
        }
        if (text == "You are not admin")
        {
            // A vanilla denial has no nonce. Reject outstanding probes and leave this
            // line visible to any other admin command which may also be waiting.
            for (int i = session.Actions.Count - 1; i >= 0; --i)
                if (session.Actions[i].Probe != null) CompleteAction(session, i, false);
        }
        return false;
    }

    private static void CompleteAction(ClientSession session, int index, bool allowed)
    {
        var action = session.Actions[index];
        session.Actions.RemoveAt(index);
        if (action.Player != null && ReferenceEquals(action.Player, Player.m_localPlayer) &&
            Time.realtimeSinceStartup < action.Deadline && ZNet.GetConnectionStatus() == ZNet.ConnectionStatus.Connected)
            action.Reply(allowed);
    }
}

[HarmonyPatch(typeof(ZNet), "OnNewConnection")]
internal static class AppearanceCommandConnectionPatch
{
    private static void Postfix(ZNet __instance, ZNetPeer peer) => AppearanceCommandAccess.Register(__instance, peer);
}

[HarmonyPatch(typeof(ZNet), "RPC_AdminList")]
internal static class AppearanceCommandAdminListPatch
{
    private static void Postfix(ZNet __instance, ZRpc rpc) => AppearanceCommandAccess.RecordAdminList(__instance, rpc);
}

[HarmonyPatch(typeof(ZNet), "RPC_RemotePrint")]
internal static class CodexCheatAdminPrintPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(ZNet __instance, ZRpc rpc, string text) => !AppearanceCommandAccess.HandleActionPrint(__instance, rpc, text);
}
