using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Tests;

public class ClassifierTests
{
    private static ModTraits Of(params ChangedThing[] things) => Classifier.Classify(things);

    [Theory]
    [InlineData("Customization: Miqo'te Female Hair 101", ModKind.Hair)]
    [InlineData("Customization: Au Ra Female Face (Iris) 1", ModKind.Face)]
    [InlineData("Customization: Face Decal 12", ModKind.Face)]
    [InlineData("Customization: All Eyes (Catchlight)", ModKind.Face)]
    [InlineData("Customization: Midlander Female Skin Textures", ModKind.Body)]
    [InlineData("Customization: Midlander Female Body 1", ModKind.Body)]
    [InlineData("Customization: Viera Female Ear 2", ModKind.EarsAndTails)]
    [InlineData("Customization: Miqo'te Female Tail 3", ModKind.EarsAndTails)]
    [InlineData("Emote: Step Dance", ModKind.Emotes)]
    [InlineData("Action: Fire", ModKind.Actions)]
    [InlineData("Fat Cat (Companion)", ModKind.Companions)]
    [InlineData("Parasol (Accessory)", ModKind.Companions)]
    [InlineData("Interface", ModKind.Interface)]
    public void Recognizes_each_kind(string name, ModKind kind)
    {
        var traits = Of(new ChangedThing(name));
        Assert.Equal(kind, traits.Main);
        Assert.True(traits.Sure);
    }

    [Theory]
    [InlineData("Body", ModKind.Clothes)]
    [InlineData("Finger", ModKind.Accessories)]
    [InlineData("Katana", ModKind.Weapons)]
    public void Recognizes_gear(string gear, ModKind kind) => Assert.Equal(kind, Of(new ChangedThing("Thing", gear)).Main);

    [Fact]
    public void Outfit_with_accessories_is_clothes()
    {
        var traits = Of(new("Robe", "Body"), new("Ring", "Finger"), new("Necklace", "Neck"));
        Assert.Equal(ModKind.Clothes, traits.Main);
        Assert.True(traits.Sure);
    }

    [Fact]
    public void Body_mod_with_smallclothes_is_body()
    {
        var traits = Of(new("Customization: Midlander Female Skin Textures"), new("Smallclothes (Body)", "Body"));
        Assert.Equal(ModKind.Body, traits.Main);
        Assert.True(traits.Sure);
    }

    [Fact]
    public void Mixed_mod_is_not_sure()
    {
        var traits = Of(new("Robe", "Body"), new("Boots", "Feet"), new("Customization: Viera Female Hair 4"));
        Assert.Equal(ModKind.Clothes, traits.Main);
        Assert.False(traits.Sure);
    }

    [Fact]
    public void Counters_and_unknown_things_are_ignored()
    {
        Assert.Null(Of(new("Animation"), new("Sound"), new("Customization: Unknown")).Main);
        Assert.True(Of(new("Animation"), new("Icon: 5"), new("Emote: Dote")).Sure);
    }
}

public class SorterTests
{
    private static readonly FolderBook Folders = new(["Clothes/Rue/a", "Emotes/CheerWave/b", "Recent/c", "Loose"]);

    private static Proposal? One(string name, string path, ModTraits traits, params SortRule[] rules) =>
        Sorter.Propose([new ModEntry("d", name, path)], new Dictionary<string, ModTraits> { ["d"] = traits },
            rules.Length > 0 ? rules : SortRule.Defaults(), Folders).SingleOrDefault();

    private static ModTraits Kind(ModKind kind) => new(kind, true, [kind], []);
    private static ModTraits Emotes(params string[] emotes) => new(ModKind.Emotes, true, [ModKind.Emotes], emotes);

    [Fact]
    public void Suggests_the_folder_of_the_rule() => Assert.Equal("Clothes", One("X", "Recent/X", Kind(ModKind.Clothes))!.Target);

    [Fact]
    public void Leaves_mods_already_in_the_folder_or_a_subfolder()
    {
        Assert.Null(One("X", "Clothes/X", Kind(ModKind.Clothes)));
        Assert.Null(One("X", "Clothes/Rue/X", Kind(ModKind.Clothes)));
        Assert.Null(One("X", "Clothes/Rue/Old/X", Kind(ModKind.Clothes)));
    }

    [Fact]
    public void Similar_folder_name_is_not_the_same_folder() =>
        Assert.Equal("Clothes", One("X", "Clothes Old/X", Kind(ModKind.Clothes))!.Target);

    [Fact]
    public void Reuses_the_existing_emote_folder() => Assert.Equal("Emotes/CheerWave", One("X", "Recent/X", Emotes("Cheer Wave"))!.Target);

    [Fact]
    public void Creates_the_emote_folder_if_there_is_none() => Assert.Equal("Emotes/Dote", One("X", "Emotes/X", Emotes("Dote"))!.Target);

    [Fact]
    public void Several_emotes_are_not_sure()
    {
        var proposal = One("X", "Recent/X", Emotes("Dote", "Hug"))!;
        Assert.Equal("Emotes", proposal.Target);
        Assert.False(proposal.Sure);
    }

    [Fact]
    public void First_matching_rule_wins()
    {
        var byName = new SortRule { NameContains = "larue", Folder = "Clothes/LaRue" };
        var byKind = new SortRule { Kind = ModKind.Clothes, Folder = "Clothes" };
        Assert.Equal("Clothes/LaRue", One("[LaRue] Dress", "Recent/X", Kind(ModKind.Clothes), byName, byKind)!.Target);
        Assert.Equal("Clothes", One("Dress", "Recent/X", Kind(ModKind.Clothes), byName, byKind)!.Target);
    }

    [Fact]
    public void Incomplete_rules_never_match()
    {
        Assert.Null(One("X", "Recent/X", Kind(ModKind.Hair), new SortRule { Folder = "All" })!.Target);
        Assert.Null(One("X", "Recent/X", Kind(ModKind.Hair), new SortRule { Kind = ModKind.Hair, Folder = " / " })!.Target);
    }

    [Fact]
    public void Unknown_mods_are_left_to_the_player()
    {
        var proposal = One("X", "Recent/X", ModTraits.Unknown)!;
        Assert.Equal(("Unorganized", false), (proposal.Target, proposal.Sure));
        Assert.Null(One("X", "Recent/X", ModTraits.Unknown, new SortRule { Kind = ModKind.Hair, Folder = "Hair" })!.Target);
    }

    [Fact]
    public void Keeps_custom_names_and_drops_automatic_numbers()
    {
        Assert.Equal("Hair/Mine", Sorter.PathIn("Hair", new ModEntry("d", "X", "Recent/Mine")));
        Assert.Equal("Hair/X", Sorter.PathIn(" Hair / ", new ModEntry("d", "X", "Recent/X (2)")));
        Assert.Equal("Hair/A\\B", Sorter.PathIn("Hair", new ModEntry("d", "A/B", "Recent/A\\B")));
    }
}
