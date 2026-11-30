using Maui.Carbon.Drive;

namespace Maui.Carbon.Tests.Drive;

public class DriveTargetTests
{
    [Fact]
    public void Type_id_text_and_index_are_read_in_order()
    {
        var target = DriveTarget.Parse("@CdsButton #save \"Save changes\" [2]");
        Assert.Equal(new DriveTarget("CdsButton", "save", "Save changes", 2), target);
    }

    [Fact]
    public void Bare_text_matches_the_first_view()
    {
        Assert.Equal(new DriveTarget(null, null, "Save", 1), DriveTarget.Parse("  Save  "));
    }

    [Fact]
    public void Unquoted_text_keeps_its_spaces()
    {
        Assert.Equal(new DriveTarget("CdsLink", null, "Open the issue", 1), DriveTarget.Parse("@CdsLink Open the issue"));
    }

    [Fact]
    public void A_type_alone_is_a_target()
    {
        Assert.Equal(new DriveTarget("CdsDropdown", null, null, 3), DriveTarget.Parse("@CdsDropdown [3]"));
    }

    [Fact]
    public void Text_that_starts_with_a_marker_character_alone_is_text()
    {
        Assert.Equal(new DriveTarget(null, null, "#", 1), DriveTarget.Parse("#"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[2]")]
    public void No_target_is_an_error(string spec)
    {
        var error = Assert.Throws<DriveException>(() => DriveTarget.Parse(spec));
        Assert.Equal("no target given", error.Message);
    }

    [Fact]
    public void Index_counts_from_one()
    {
        Assert.Throws<DriveException>(() => DriveTarget.Parse("Save [0]"));
    }

    [Fact]
    public void The_written_form_reads_back_the_same()
    {
        var target = new DriveTarget("CdsButton", "save", "Save", 2);
        Assert.Equal("@CdsButton #save \"Save\" [2]", target.ToString());
        Assert.Equal(target, DriveTarget.Parse(target.ToString()));
    }
}
