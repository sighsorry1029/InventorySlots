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
        internal Player? Requester;
        internal int RequestId;
        internal float Expires;
        internal AppearanceCommandPermission Verdict;

        internal ClientSession(ZNet network) => Network = network;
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

    internal static AppearanceCommandPermission Check(Player player)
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
        if (ReferenceEquals(session.Requester, player) && now < session.Expires)
        {
            var result = session.Verdict;
            if (result != AppearanceCommandPermission.Pending) session.Requester = null;
            return result;
        }

        session.Requester = player;
        session.RequestId = session.RequestId == int.MaxValue ? 1 : session.RequestId + 1;
        session.Expires = now + ReplyLifetime;
        session.Verdict = AppearanceCommandPermission.Pending;
        peer.m_rpc.Invoke(QueryRpc, session.RequestId);
        return AppearanceCommandPermission.Pending;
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
