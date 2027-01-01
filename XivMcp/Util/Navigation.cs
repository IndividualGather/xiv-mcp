using System;
using System.Numerics;
using System.Threading.Tasks;
using XivMcp.Maps;
using XivMcp.Mcp;

namespace XivMcp.Util;

/// <summary>
/// Movement through MappingTheRealm or vnavmesh (pathfinding inside a zone) and Lifestream (teleports, housing, inns, workshop) — the
/// same public IPC that AutoDuty, AutoRetainer and GatherBuddy Reborn use. All are optional; each feature checks what is installed.
/// MappingTheRealm, vnavmesh's successor, walks when it is loaded (see <see cref="Navigators"/>), otherwise vnavmesh.
/// </summary>
internal static class Navigation
{
    public const string Vnavmesh = Navigators.Vnavmesh;
    public const string MappingTheRealm = Navigators.MappingTheRealm;
    public const string Lifestream = "Lifestream";

    public static NavigatorKind Navigator => Navigators.Pick(PluginCompat.IsLoaded(MappingTheRealm), PluginCompat.IsLoaded(Vnavmesh));

    /// <summary>A navigation plugin is loaded, so XIV MCP can walk the character.</summary>
    public static bool NavigatorLoaded => Navigator != NavigatorKind.None;

    /// <summary>The navigation plugin's name, for messages: "MappingTheRealm" or "vnavmesh".</summary>
    public static string NavigatorName => Navigators.Name(Navigator);

    public static bool LifestreamLoaded => PluginCompat.IsLoaded(Lifestream);

    // Mirrors of Lifestream's enums (Dalamud converts between same-named enum values across plugins, as ECommons does).
    public enum PropertyType { Auto, Home, FC, Apartment, Inn, Shared_Estate }
    public enum HouseEnterMode { None, Walk_to_door, Enter_house, Enter_workshop }

    // ------------------------------------------------------------------ walking (MappingTheRealm or vnavmesh)

    /// <summary>The route XIV MCP last asked MappingTheRealm for; it runs until the character is in range or it fails.</summary>
    private static Task? route;

    /// <summary>Whether the navigation plugin has a mesh for this zone, so a path can be planned.</summary>
    public static bool NavReady => Navigator switch
    {
        NavigatorKind.MappingTheRealm => Func<bool>("MappingTheRealm.IsReady") && MeshStatus() is var m &&
            Navigators.MeshReady(true, m.TerritoryId, m.GroundReady, Svc.ClientState.TerritoryType),
        _ => Func<bool>("vnavmesh.Nav.IsReady"),
    };

    /// <summary>The character moves along a path, or the navigation plugin is still planning it.</summary>
    public static bool PathRunning => Navigator switch
    {
        NavigatorKind.MappingTheRealm => Navigators.Moving(route is { IsCompleted: false },
            Func<bool>("MappingTheRealm.IsMoving") || Func<bool>("MappingTheRealm.IsPathing"), Func<bool>("MappingTheRealm.IsPathfinding")),
        _ => Func<bool>("vnavmesh.Path.IsRunning") || Func<bool>("vnavmesh.SimpleMove.PathfindInProgress"),
    };

    /// <summary>The character follows a computed path (not still waiting for the navigation plugin to compute it).</summary>
    public static bool PathWalking => Navigator switch
    {
        NavigatorKind.MappingTheRealm => Func<bool>("MappingTheRealm.IsMoving") && !Func<bool>("MappingTheRealm.IsPathfinding"),
        _ => Func<bool>("vnavmesh.Path.IsRunning") && !Func<bool>("vnavmesh.SimpleMove.PathfindInProgress"),
    };

    /// <summary>
    /// How far the character still has to go along the path vnavmesh follows, or null when no path is known. A path that goes
    /// around a wall can lead away from the target for a while; measured along the path, it still gets shorter. MappingTheRealm
    /// does not list its waypoints, so callers fall back to the straight distance there.
    /// </summary>
    public static float? PathLeft(Vector3 from)
    {
        if (Navigator != NavigatorKind.Vnavmesh) return null;
        try
        {
            var waypoints = Svc.PluginInterface.GetIpcSubscriber<System.Collections.Generic.List<Vector3>>("vnavmesh.Path.ListWaypoints").InvokeFunc();
            return waypoints is { Count: > 0 } ? Maps.Approach.PathLength(from, waypoints) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Pathfinds and walks (or flies, when mounted where flying is allowed) to within <paramref name="range"/> of a point. True when
    /// the navigation plugin took the request. MappingTheRealm decides itself whether to fly, so <paramref name="fly"/> only counts for
    /// vnavmesh.
    /// </summary>
    public static bool MoveCloseTo(Vector3 target, float range, bool fly = false)
    {
        if (Navigator != NavigatorKind.MappingTheRealm)
            return Svc.PluginInterface.GetIpcSubscriber<Vector3, bool, float, bool>("vnavmesh.SimpleMove.PathfindAndMoveCloseTo").InvokeFunc(target, fly, range);
        try
        {
            var next = Svc.PluginInterface.GetIpcSubscriber<uint, Vector3, float, bool, MovementOptions?, Task>("MappingTheRealm.PathToArea")
                .InvokeFunc(Svc.ClientState.TerritoryType, target, MathF.Max(range, 0.1f), true, null);
            route = next;
            _ = next.ContinueWith(t => Svc.Log.Info($"MappingTheRealm did not reach {target}: {t.Exception?.GetBaseException().Message}"),
                TaskContinuationOptions.OnlyOnFaulted);
            return !next.IsFaulted;
        }
        catch (Exception ex) when (!PluginCompat.IsLoaded(Vnavmesh))
        {
            // MappingTheRealm also answers vnavmesh's calls while vnavmesh is off, with vnavmesh's own "close to" move.
            Svc.Log.Info($"MappingTheRealm did not take the route to {target} ({ex.Message}); asking through its vnavmesh bridge.");
            try { return Svc.PluginInterface.GetIpcSubscriber<Vector3, bool, float, bool>("vnavmesh.SimpleMove.PathfindAndMoveCloseTo").InvokeFunc(target, fly, range); }
            catch (Exception) { return false; }
        }
        catch (Exception ex)
        {
            Svc.Log.Info($"MappingTheRealm did not take the route to {target}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The nearest point the character can walk to within <paramref name="halfExtentXZ"/> sideways and <paramref name="halfExtentY"/>
    /// up or down, or null when there is none (or no navigation plugin).
    /// </summary>
    public static Vector3? NearestReachable(Vector3 point, float halfExtentXZ, float halfExtentY) => Navigator switch
    {
        NavigatorKind.MappingTheRealm => Query<Vector3, float, float, Vector3?>("MappingTheRealm.GetNearestPointOnMesh", point, halfExtentXZ, halfExtentY),
        NavigatorKind.Vnavmesh => Query<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPointReachable", point, halfExtentXZ, halfExtentY),
        _ => null,
    };

    /// <summary>Whether the character can walk at this spot: there is ground within <paramref name="halfExtentY"/> above or below it.</summary>
    public static bool IsWalkable(Vector3 point, float halfExtentY) => Navigator switch
    {
        NavigatorKind.MappingTheRealm => NearestReachable(point, OnSpot, halfExtentY) is { } ground &&
            new Vector2(ground.X - point.X, ground.Z - point.Z).Length() <= OnSpot,
        NavigatorKind.Vnavmesh => Query<Vector3, float, bool, bool>("vnavmesh.Query.Mesh.IsPointOnMesh", point, halfExtentY, false),
        _ => false,
    };

    private const float OnSpot = 0.25f; // yalms sideways a point on the ground may be from the asked spot

    /// <summary>
    /// Jumps, as a player would to get over a low obstacle the path runs into (GeneralAction row 2, as AutoDuty and BossMod jump).
    /// False when the game did not take it (already in the air, casting, in a conversation). Framework thread.
    /// </summary>
    public static unsafe bool Jump()
    {
        if (Svc.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.Jumping]) return false;
        return FFXIVClientStructs.FFXIV.Client.Game.ActionManager.Instance()->UseAction(FFXIVClientStructs.FFXIV.Client.Game.ActionType.GeneralAction, JumpAction);
    }

    private const uint JumpAction = 2; // GeneralAction row "Jump"

    public static void StopMoving()
    {
        switch (Navigator)
        {
            case NavigatorKind.MappingTheRealm:
                route = null;
                Try(() => Svc.PluginInterface.GetIpcSubscriber<object>("MappingTheRealm.Stop").InvokeAction());
                break;
            case NavigatorKind.Vnavmesh:
                Try(() => Svc.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Path.Stop").InvokeAction());
                Try(() => Svc.PluginInterface.GetIpcSubscriber<object>("vnavmesh.Nav.PathfindCancelAll").InvokeAction());
                break;
        }
    }

    private static (uint TerritoryId, bool GroundReady, bool FlightReady, bool JumpsReady, bool IsBuilding, float Progress) MeshStatus() =>
        Func<(uint, bool, bool, bool, bool, float)>("MappingTheRealm.GetMeshStatus");

    /// <summary>
    /// MappingTheRealm's route options. Dalamud matches IPC types by shape, so XIV MCP declares its own; null uses the player's
    /// settings in MappingTheRealm.
    /// </summary>
    internal sealed record MovementOptions;

    // ------------------------------------------------------------------ Lifestream

    public static bool LifestreamBusy => LifestreamLoaded && Func<bool>("Lifestream.IsBusy");

    public static void LifestreamAbort()
    {
        if (LifestreamLoaded) Try(() => Svc.PluginInterface.GetIpcSubscriber<object>("Lifestream.Abort").InvokeAction());
    }

    /// <summary>Teleports to a property (Auto = Lifestream's configured property priority) and walks in.</summary>
    public static void GoToProperty(PropertyType type, HouseEnterMode mode) =>
        Svc.PluginInterface.GetIpcSubscriber<PropertyType, HouseEnterMode?, object>("Lifestream.EnqueuePropertyShortcut").InvokeAction(type, mode);

    /// <summary>Goes to an inn room (null = Lifestream's preferred inn).</summary>
    public static void GoToInn() =>
        Svc.PluginInterface.GetIpcSubscriber<int?, object>("Lifestream.EnqueueInnShortcut").InvokeAction(null);

    /// <summary>
    /// Takes the aethernet from the shard the player stands at (within about 4.6 yalms) to the shard of that name (PlaceName row). True
    /// means Lifestream took the request, not that the trip happened: the destination may be missing from the shard's menu.
    /// </summary>
    public static bool AethernetTo(uint placeName) =>
        Svc.PluginInterface.GetIpcSubscriber<uint, bool>("Lifestream.AethernetTeleportByPlaceNameId").InvokeFunc(placeName);

    /// <summary>Uses the Foundation's aetheryte, within reach, to travel to the Firmament. True means Lifestream took the request.</summary>
    public static bool AethernetToFirmament() =>
        Svc.PluginInterface.GetIpcSubscriber<bool>("Lifestream.AethernetTeleportToFirmament").InvokeFunc();

    public static bool CanMoveToWorkshop => LifestreamLoaded && Func<bool>("Lifestream.CanMoveToWorkshop");

    public static void MoveToWorkshop() => Svc.PluginInterface.GetIpcSubscriber<object>("Lifestream.MoveToWorkshop").InvokeAction();

    public static bool? HasFcHouse => NullableFunc("Lifestream.HasFreeCompanyHouse");
    public static bool? HasHouse => NullableFunc("Lifestream.HasPrivateHouse");
    public static bool? HasApartment => NullableFunc("Lifestream.HasApartment");

    // ------------------------------------------------------------------ helpers

    private static T Func<T>(string name)
    {
        try { return Svc.PluginInterface.GetIpcSubscriber<T>(name).InvokeFunc(); }
        catch (Exception ex) { throw new ToolException($"{name.Split('.')[0]} did not answer ({ex.GetType().Name}). Is it enabled and up to date?"); }
    }

    private static TResult? Query<T1, T2, T3, TResult>(string name, T1 a, T2 b, T3 c)
    {
        try { return Svc.PluginInterface.GetIpcSubscriber<T1, T2, T3, TResult>(name).InvokeFunc(a, b, c); }
        catch (Exception ex) { Svc.Log.Debug($"IPC {name} failed: {ex.Message}"); return default; }
    }

    private static bool? NullableFunc(string name)
    {
        try { return Svc.PluginInterface.GetIpcSubscriber<bool?>(name).InvokeFunc(); }
        catch { return null; }
    }

    private static void Try(Action a)
    {
        try { a(); }
        catch (Exception ex) { Svc.Log.Debug($"Navigation IPC failed: {ex.Message}"); }
    }
}
