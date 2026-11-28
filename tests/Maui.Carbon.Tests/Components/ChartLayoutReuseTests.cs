using System.Reflection;

namespace Maui.Carbon.Tests.Components;

/// <summary>Rebuilds and side nav changes that must not lay out views they did not change.</summary>
public class ChartLayoutReuseTests
{
    static readonly CdsChartPoint[] Points =
    [
        new() { Group = "Qty", Key = "Misc", Value = 65000 },
        new() { Group = "More", Key = "Misc", Value = 29123 },
        new() { Group = "Sold", Key = "Misc", Value = 35213 },
    ];

    [Fact]
    public void A_rebuild_with_the_same_groups_keeps_the_legend_children()
    {
        // Off screen a rebuild runs at once, so every property change below updates the legend.
        var chart = new CdsSimpleBarChart { Data = Points };
        var host = (Layout)chart.Legend.Content;
        var before = host.Children.ToList();
        Assert.Equal(3, before.Count);
        var changes = 0;
        host.ChildAdded += (_, _) => changes++;
        host.ChildRemoved += (_, _) => changes++;

        chart.SelectedGroups = ["More"];
        chart.SelectedGroups = null;

        Assert.Equal(0, changes);
        Assert.Equal(before, host.Children.ToList());
        Assert.All(chart.Legend.Items, i => Assert.True(i.IsActive));
    }

    [Fact]
    public void A_new_group_updates_the_legend_children()
    {
        var chart = new CdsSimpleBarChart { Data = Points };
        chart.Data = Points.Append(new CdsChartPoint { Group = "Restocking", Key = "Misc", Value = 5000 }).ToArray();
        Assert.Equal(4, ((Layout)chart.Legend.Content).Children.Count);
        Assert.Equal("Restocking", chart.Legend.Items[3].Group);
    }

    static readonly PropertyInfo Constraint = typeof(VisualElement).GetProperty("Constraint", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [Fact]
    public void Side_nav_rows_have_a_fixed_constraint_and_menus_do_not()
    {
        // A fixed constraint is where MAUI stops a measure invalidation: the current row's label turning semibold then
        // lays out only that row, not every row of the side nav.
        var link = new CdsSideNavLink("Home");
        var item = new CdsSideNavMenuItem("Buttons");
        var menu = new CdsSideNavMenu { Text = "Actions" };
        menu.Items.Add(item);
        _ = new CdsSideNavItems { link, menu };

        Assert.Equal(LayoutConstraint.Fixed, Constraint.GetValue(link));
        Assert.Equal(LayoutConstraint.Fixed, Constraint.GetValue(item));
        Assert.NotEqual(LayoutConstraint.Fixed, Constraint.GetValue(menu));
    }
}
