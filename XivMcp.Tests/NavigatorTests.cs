using System.Collections.Generic;
using System.Linq;
using XivMcp.Integrations;
using XivMcp.Maps;

namespace XivMcp.Tests;

public class NavigatorTests
{
    [Fact]
    public void MappingTheRealm_is_preferred_over_vnavmesh()
    {
        Assert.Equal(NavigatorKind.MappingTheRealm, Navigators.Pick(mappingTheRealm: true, vnavmesh: true));
        Assert.Equal(NavigatorKind.MappingTheRealm, Navigators.Pick(mappingTheRealm: true, vnavmesh: false));
    }

    [Fact]
    public void Vnavmesh_walks_when_MappingTheRealm_is_missing()
    {
        Assert.Equal(NavigatorKind.Vnavmesh, Navigators.Pick(mappingTheRealm: false, vnavmesh: true));
        Assert.Equal(NavigatorKind.None, Navigators.Pick(mappingTheRealm: false, vnavmesh: false));
    }

    [Fact]
    public void Navigators_are_named_as_the_player_reads_them()
    {
        Assert.Equal("MappingTheRealm", Navigators.Name(NavigatorKind.MappingTheRealm));
        Assert.Equal("vnavmesh", Navigators.Name(NavigatorKind.Vnavmesh));
    }

    [Fact]
    public void A_route_of_ours_keeps_the_character_moving_until_it_ends()
    {
        // MappingTheRealm plans a route before it moves; our route still running counts as moving.
        Assert.True(Navigators.Moving(ownRoutePending: true, following: false, pathfinding: false));
        Assert.True(Navigators.Moving(ownRoutePending: false, following: true, pathfinding: false));
        Assert.True(Navigators.Moving(ownRoutePending: false, following: false, pathfinding: true));
        Assert.False(Navigators.Moving(ownRoutePending: false, following: false, pathfinding: false));
    }

    [Fact]
    public void The_mesh_is_ready_only_for_the_zone_the_character_is_in()
    {
        Assert.True(Navigators.MeshReady(ready: true, meshTerritory: 132, groundReady: true, territory: 132));
        Assert.False(Navigators.MeshReady(ready: true, meshTerritory: 129, groundReady: true, territory: 132)); // still the last zone's mesh
        Assert.False(Navigators.MeshReady(ready: true, meshTerritory: 132, groundReady: false, territory: 132));
        Assert.False(Navigators.MeshReady(ready: false, meshTerritory: 132, groundReady: true, territory: 132));
    }

    [Theory]
    [InlineData("navigate_to")]
    [InlineData("buy_item")]
    [InlineData("turn_in_collectables")]
    public void Walking_works_with_either_navigator(string tool)
    {
        var walk = Assert.Single(ToolRequirements.For(tool), r => r.PluginId == "MappingTheRealm");
        Assert.Equal(["vnavmesh"], walk.Alternatives);
    }

    [Fact]
    public void Plugins_that_walk_with_vnavmesh_also_walk_with_MappingTheRealm()
    {
        // MappingTheRealm answers vnavmesh's IPC for plugins that still call it, while vnavmesh is off.
        var quests = ToolRequirements.For("do_quests").Single(r => r.PluginId == "vnavmesh");
        Assert.Contains("MappingTheRealm", quests.Alternatives);
        var deliveries = ToolRequirements.For("do_custom_deliveries").Single(r => r.PluginId == "vnavmesh");
        Assert.Contains("MappingTheRealm", deliveries.Alternatives);
    }

    [Fact]
    public void A_loaded_MappingTheRealm_keeps_vnavmesh_off()
    {
        // Turning vnavmesh on next to MappingTheRealm would take vnavmesh's IPC away from it.
        var plugins = new Dictionary<string, PluginInstall> { ["MappingTheRealm"] = PluginInstall.Loaded, ["vnavmesh"] = PluginInstall.Off, ["Lifestream"] = PluginInstall.Loaded };
        Assert.Empty(OnDemandPlugins.ToTurnOn("navigate_to", p => plugins.GetValueOrDefault(p, PluginInstall.Missing)));
    }

    [Fact]
    public void MappingTheRealm_is_installed_from_the_puni_sh_repository() =>
        Assert.Equal("https://love.puni.sh/ment.json", PluginCatalog.Find("MappingTheRealm")?.Repo);
}
