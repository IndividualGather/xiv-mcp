namespace XivMcp.Maps;

/// <summary>Which plugin walks and flies the character inside a zone.</summary>
public enum NavigatorKind { None, MappingTheRealm, Vnavmesh }

/// <summary>
/// Picking the navigation plugin: MappingTheRealm, vnavmesh's successor, when it is loaded, otherwise vnavmesh. MappingTheRealm also
/// answers vnavmesh's IPC for plugins that still call it, but only while vnavmesh is off, so the two are not meant to run together.
/// </summary>
public static class Navigators
{
    public const string MappingTheRealm = "MappingTheRealm";
    public const string Vnavmesh = "vnavmesh";

    public static NavigatorKind Pick(bool mappingTheRealm, bool vnavmesh) =>
        mappingTheRealm ? NavigatorKind.MappingTheRealm : vnavmesh ? NavigatorKind.Vnavmesh : NavigatorKind.None;

    public static string Name(NavigatorKind kind) => kind switch
    {
        NavigatorKind.MappingTheRealm => MappingTheRealm,
        NavigatorKind.Vnavmesh => Vnavmesh,
        _ => "no navigation plugin",
    };

    /// <summary>
    /// Whether MappingTheRealm moves the character: it first plans a route (pathfinding), then follows it. A route XIV MCP asked for
    /// counts until its task ends, as it can mount, fly or take a shortcut between planning and following.
    /// </summary>
    public static bool Moving(bool ownRoutePending, bool following, bool pathfinding) => ownRoutePending || following || pathfinding;

    /// <summary>
    /// Whether MappingTheRealm can plan a path here: it is ready, and its ground mesh is built for the zone the character is in. Right
    /// after a teleport it can still hold the last zone's mesh.
    /// </summary>
    public static bool MeshReady(bool ready, uint meshTerritory, bool groundReady, uint territory) =>
        ready && groundReady && meshTerritory == territory;
}
