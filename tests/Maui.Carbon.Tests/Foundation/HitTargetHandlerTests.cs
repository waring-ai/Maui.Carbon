using Microsoft.Maui.Handlers;

namespace Maui.Carbon.Tests.Foundation;

public class HitTargetHandlerTests
{
    [Fact]
    public void The_hit_target_mapper_skips_the_buttons_text_image_and_chrome_mappers()
    {
        var keys = CdsHitTargetHandler.HitTargetMapper.GetKeys().ToHashSet();

        // A hit target has none of these; mapping them cost time on every hit target as its handler connected.
        foreach (var key in new[] { "Text", "TextColor", "Font", "CharacterSpacing", "Source", "Padding", "StrokeThickness", "StrokeColor", "CornerRadius" })
            Assert.DoesNotContain(key, keys);
        // The view's own mappings and the hit target's still run.
        foreach (var key in new[] { nameof(IView.Background), nameof(IView.IsEnabled), "Semantics", nameof(CdsHitTarget.Role), nameof(CdsHitTarget.IsChecked), nameof(CdsHitTarget.IsTabStop) })
            Assert.Contains(key, keys);
        Assert.True(ViewHandler.ViewMapper.GetKeys().All(keys.Contains));
    }
}
