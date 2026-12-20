using System.IO.Compression;
using System.Text;
using UlaspModOrganizer.Sorting;

namespace UlaspModOrganizer.Tests;

public class PresetAndAdultTests
{
    private static string Pack(string json)
    {
        using var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, CompressionLevel.SmallestSize)) zip.Write(Encoding.UTF8.GetBytes(json));
        return "UMO1:" + Convert.ToBase64String(packed.ToArray());
    }

    [Fact]
    public void Shared_preset_comes_back_the_same()
    {
        var preset = new RulePreset { Name = "Mis reglas ★", Rules = SortRule.Defaults() };
        preset.Rules.Insert(0, new SortRule { Kind = ModKind.Clothes, Folder = "C", FolderPerBody = true, Bodies = FolderWords.DefaultBodies, SinglesApart = true, SinglesFolder = "One" });
        preset.Rules.Insert(0, new SortRule { Kind = ModKind.Emotes, AdultOnly = true, OnlyWords = true, NameContains = "x", Excluded = ["z"], Folder = "Emotes/+18", FolderPerAuthor = true, FolderPerPose = true, Poses = FolderWords.DefaultPoses, PacksApart = true, PacksFolder = "Big", PackSize = 30, PackEmotes = 9 });
        var back = RuleCode.Decode($"  {RuleCode.Encode(preset)}\n")!;
        Assert.Equal(preset.Name, back.Name);
        Assert.True(back.HasSameRules(preset.Rules));
        back.Rules[0].Words.Add("y");
        Assert.False(back.HasSameRules(preset.Rules));
        back.Rules[0].Words.Remove("y");
        back.Rules[3].Folder = "Other";
        Assert.False(back.HasSameRules(preset.Rules));
    }

    [Fact]
    public void Bad_codes_are_rejected()
    {
        var good = RuleCode.Encode(new RulePreset { Name = "A", Rules = SortRule.Defaults() });
        foreach (var code in new[] { null, "", "hello", "UMO1:", "UMO1:%%%", "UMO1:aGVsbG8=", good[..(good.Length / 2)], new string('A', 60_000),
                     Pack("null"), Pack("{}"), Pack("[1]"), Pack("""{"Name":"A","Rules":[]}"""), Pack("""{"Name":"A","Rules":[null]}"""),
                     Pack("""{"Name":"A","Rules":[{"Type":"Nope","Folder":"A"}]}"""), Pack("""{"Name":"A","Rules":[{"Type":"99","Folder":"A"}]}"""),
                     Pack(new string(' ', 5_000_000)) })
            Assert.Null(RuleCode.Decode(code));
    }

    [Fact]
    public void Shared_text_is_cleaned()
    {
        var json = "{\"Name\":\"A\\nB" + new string('x', 500) + "\",\"Rules\":[{\"Type\":\"Clothes\",\"Folder\":\"/A//B/\",\"PerEmote\":true}]}";
        var preset = RuleCode.Decode(Pack(json))!;
        Assert.Equal(60, preset.Name.Length);
        Assert.StartsWith("ABx", preset.Name);
        Assert.Equal("A/B", preset.Rules[0].Folder);
        Assert.False(preset.Rules[0].FolderPerEmote);
    }

    private static readonly ModTraits Emote = new(ModKind.Emotes, true, [ModKind.Emotes], ["Sit"]);

    private static List<SortRule> Rules(string adultFolder) =>
        [new() { Kind = ModKind.Emotes, AdultOnly = true, Folder = adultFolder }, new() { Kind = ModKind.Emotes, Folder = "Emotes" }];

    private static Proposal? Propose(string name, string path, ModInfo? info, string adultFolder = "Emotes/+18")
    {
        List<ModEntry> mods = [new("d", name, path), new("other", "Other", $"{adultFolder}/Solo/Other")];
        var infos = new Dictionary<string, ModInfo> { ["other"] = new("Someone", "", []) };
        if (info is not null) infos["d"] = info;
        return Sorter.Propose(mods, mods.ToDictionary(m => m.Directory, _ => Emote), Rules(adultFolder), new FolderBook(mods.Select(m => m.Path)),
            infos, new AdultFinder(mods, infos)).SingleOrDefault();
    }

    [Theory]
    [InlineData("Dance [NSFW]", "", "", "", "Emotes/+18", true)]
    [InlineData("Dance (18+)", "", "", "", "Emotes/+18", true)]
    [InlineData("Dance", "", "", "nsfw", "Emotes/+18", false)]
    [InlineData("Dance", "Else", "An erotic dance", "", "Emotes", true)]
    [InlineData("Dance", "", "This is an NSFW animation", "", "Emotes/+18", false)]
    [InlineData("Dance", "someone ", "", "", "Emotes/+18", false)]
    [InlineData("Dance 21+", "", "", "", "Emotes/+18", true)]
    [InlineData("Reverse Cowgirl", "", "", "", "Emotes/+18", false)]
    [InlineData("Dance", "Else", "Not NSFW. Use with explicit permission.", "cute", "Emotes", true)]
    [InlineData("Dance +180 poses 2018+1", "Else", "Essex", "", "Emotes", true)]
    public void Adult_mods_go_to_their_own_folder(string name, string author, string description, string tag, string folder, bool sure)
    {
        var proposal = Propose(name, name, new ModInfo(author, description, [tag]))!;
        Assert.Equal((folder, sure), (proposal.Target, proposal.Sure));
    }

    [Fact]
    public void Adult_rules_still_look_at_names_without_info() => Assert.Equal("Emotes/+18", Propose("Dance NSFW", "x", null)!.Target);

    // Aunque nada diga que es +18 y la carpeta no esté dentro de Emotes.
    [Fact]
    public void Mods_already_in_the_adult_folder_stay() => Assert.Null(Propose("Dance", "Private/Solo/Dance", new ModInfo("Else", "", []), "Private"));

    [Fact]
    public void Mods_directly_in_the_adult_folder_stay() => Assert.Null(Propose("Dance", "Private/Dance", new ModInfo("Else", "", []), "Private"));

    private static string? Target(string name, string path, SortRule rule, bool nsfw = true)
    {
        List<ModEntry> mods = [new("d", name, path)];
        var infos = new Dictionary<string, ModInfo> { ["d"] = new("Mittens", "", [], [], ["nsfw"]) };
        return Sorter.Propose(mods, mods.ToDictionary(m => m.Directory, _ => Emote), [rule, new() { Kind = ModKind.Emotes, Folder = "Emotes" }],
            new FolderBook([path]), infos, nsfw ? new AdultFinder(mods, infos) : null).SingleOrDefault()?.Target;
    }

    private static SortRule ByPose(string contains = "", bool author = true) => new()
    {
        Kind = ModKind.Emotes, AdultOnly = true, OnlyWords = true, NameContains = contains, Folder = "Emotes/NSFW", FolderPerAuthor = author, FolderPerPose = true, Poses = FolderWords.DefaultPoses,
    };

    [Fact]
    public void Adult_mods_are_split_by_author_and_pose()
    {
        Assert.Equal("Emotes/NSFW/Mittens/Leg Up", Target("Leg Up Doggy", "x", ByPose()));
        Assert.Equal("Emotes/NSFW/Mittens", Target("Claimed", "x", ByPose()));
        Assert.Equal("Emotes/NSFW/Doggy", Target("Doggy Slam", "x", ByPose("mittens", author: false))); // coincide por el autor
        Assert.Equal("Emotes", Target("Doggy Slam", "x", ByPose(), nsfw: false));
    }

    [Fact]
    public void Adult_mods_only_go_deeper_from_where_they_are()
    {
        Assert.Equal("Emotes/NSFW/Mittens/Doggy", Target("Doggy Slam", "Emotes/NSFW/Mittens/x", ByPose()));
        Assert.Equal("Emotes/NSFW/Mittens/Doggy", Target("Doggy Slam", "Emotes/NSFW/x", ByPose()));
        Assert.Null(Target("Doggy Slam", "Emotes/NSFW/Mittens/Doggy/x", ByPose()));
        Assert.Null(Target("Doggy Slam", "Emotes/NSFW/Multiple/x", ByPose()));
        Assert.Null(Target("Doggy Slam", "Emotes/NSFW/x", ByPose(), nsfw: false));
    }

    [Theory]
    [InlineData("LegUp v2", "Leg Up")]
    [InlineData("leg-up", "Leg Up")]
    [InlineData("Standing BJ", "BJ")]
    [InlineData("Subject", null)]
    [InlineData("BJorn", null)]
    [InlineData("Doggystyle", "Doggy")]
    [InlineData("", null)]
    public void Poses_are_found_in_names(string name, string? folder) => Assert.Equal(folder, new FolderWords(FolderWords.DefaultPoses).Find(name));

    [Fact]
    public void Pose_text_can_be_anything()
    {
        var poses = new FolderWords("\n:\n: a\r\n/ /: b\nKneeling\r\nA/B: c, ,");
        Assert.Equal("Kneeling", poses.Find("Kneeling one"));
        Assert.Equal("A/B", poses.Find("c"));
        Assert.Null(poses.Find("a b"));
    }

    [Fact]
    public void Old_rules_with_one_text_are_read()
    {
        var rule = Newtonsoft.Json.JsonConvert.DeserializeObject<SortRule>("""{"NameContains":"rue, la rue","Kind":1,"Folder":"A"}""")!;
        Assert.Equal(["rue", "la rue"], rule.Words);
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(rule);
        Assert.DoesNotContain("NameContains", json);
        Assert.True(rule.SameAs(Newtonsoft.Json.JsonConvert.DeserializeObject<SortRule>(json)!));
        rule.Clone().Words.Add("x");
        Assert.Equal(2, rule.Words.Count);
    }

    [Theory]
    [InlineData("Dress for Rue", true)]
    [InlineData("[LaRue] Dress", false)] // "rue" no es "LaRue"
    [InlineData("Yas dress", true)]
    [InlineData("Dress", false)]
    public void Any_of_the_words_is_enough(string name, bool matches) =>
        Assert.Equal(matches, new SortRule { Words = ["rue", "yas"], Folder = "A" }.Matches(new ModText([name], []), ModTraits.Unknown));

    private static Proposal? Dress(string name, string path, int pieces, string[] options, string description = "", bool singles = true, string? bodies = null)
    {
        var mod = new ModEntry("d", name, path);
        var rule = new SortRule { Kind = ModKind.Clothes, Folder = "Clothes", FolderPerBody = true, Bodies = bodies ?? FolderWords.DefaultBodies, SinglesApart = singles };
        return Sorter.Propose([mod], new Dictionary<string, ModTraits> { ["d"] = new(ModKind.Clothes, true, [ModKind.Clothes], [], pieces) }, [rule],
            new FolderBook([path]), new Dictionary<string, ModInfo> { ["d"] = new("", description, [], options) }).SingleOrDefault();
    }

    [Fact]
    public void Clothes_are_split_by_body_and_single_pieces()
    {
        Assert.Equal("Clothes/LaRue", Dress("Dress", "x", 3, ["Size", "Rue M", "LaRue M"])!.Target);
        Assert.Equal("Clothes/Rue", Dress("Dress", "x", 3, ["Rue M", "LaRue M"], bodies: "Rue: rue\nLaRue: larue")!.Target);
        Assert.Equal("Clothes/Solo stuff", Dress("Shoes for Rue", "x", 1, [])!.Target);
        Assert.Equal("Clothes/Rue", Dress("Shoes for Rue", "x", 1, [], singles: false)!.Target);
        Assert.Equal("Clothes", Dress("Dress", "x", 3, ["Red"])!.Target);
        Assert.Equal(("Clothes/Rue", false), Dress("Dress", "x", 3, [], "Works with Rue") is { } p ? (p.Target, p.Sure) : default);
        Assert.Null(Dress("Dress Rue", "Clothes/Mine/x", 3, []));
        Assert.Equal("Clothes/Rue", Dress("Dress Rue", "Clothes/x", 3, [])!.Target);
    }

    [Fact]
    public void Pieces_are_counted_by_type()
    {
        Assert.Equal(1, Classifier.Classify([new("A", "Feet"), new("B", "Feet"), new("Icon: 1")]).Pieces);
        Assert.Equal(2, Classifier.Classify([new("A", "Feet"), new("B", "Neck")]).Pieces);
    }

    private const string Face = "chara/human/c0801/obj/face/f0001/", Skin = "chara/human/c0201/obj/body/b0001/texture/c0201b0001_base.tex";

    [Theory]
    [InlineData("A", "", ModKind.Sculpts, true, Face + "model/c0801f0001_fac.mdl", Face + "texture/c0801f0001_fac_base.tex", "chara/common/texture/eye/eye01_base.tex")]
    [InlineData("Lashes for X Sculpt", "", ModKind.Makeup, true, Face + "texture/c0801f0001_etc_norm.tex")]
    [InlineData("A", "", ModKind.Eyes, true, "chara/common/texture/eye/eye01_base.tex")]
    [InlineData("A", "", ModKind.Eyes, true, Face + "material/mt_c0801f0001_iri_a.mtrl")]
    [InlineData("A", "", ModKind.Skins, true, Skin, Face + "texture/c0801f0001_fac_base.tex")]
    [InlineData("Scales", "", ModKind.Skins, true, Skin, Face + "texture/a.tex", Face + "model/a.mdl", "chara/human/c1401/obj/tail/t0001/texture/c1401t0001_etc_base.tex")]
    [InlineData("A", "My first tattoo", ModKind.Tattoos, true, "chara/bibo_mid_base.tex")]
    [InlineData("A", "", ModKind.Tattoos, false, "chara/bibo_mid_base.tex")]
    [InlineData("Soft Skin", "", ModKind.Skins, true, Skin)]
    public void Looks_are_told_apart_by_their_files(string name, string description, ModKind kind, bool sure, params string[] files)
    {
        var detail = LookClassifier.Classify(files, name, new ModInfo("", description, []))!;
        Assert.Equal((kind, sure), (detail.Kind, detail.Sure));
    }

    [Theory]
    [InlineData(Skin, "chara/human/c0201/obj/body/b0001/model/c0201b0001_top.mdl")] // un cuerpo
    [InlineData(Skin, "chara/equipment/e6001/model/c0201e6001_top.mdl")] // ropa con su piel
    [InlineData(Skin, "chara/human/c1401/obj/tail/t0002/model/c1401t0002_til.mdl")] // una cola nueva
    [InlineData("ui/icon/1.tex")]
    [InlineData]
    public void Other_mods_have_no_look(params string[] files) => Assert.Null(LookClassifier.Classify(files, "Tattoo", null));

    [Fact]
    public void Specific_rules_win_and_general_ones_still_work()
    {
        var detail = new LookDetail(ModKind.Eyes, true, "");
        string? Target(List<SortRule> rules) => Sorter.Propose([new("d", "X", "X")],
            new Dictionary<string, ModTraits> { ["d"] = LookClassifier.Refine(ModTraits.Unknown, detail) }, rules, new FolderBook([])).Single().Target;
        Assert.Equal("Skins/Eyes", Target(SortRule.Defaults()));
        Assert.Equal("Face", Target([new() { Kind = ModKind.Face, Folder = "Face" }]));
        Assert.Equal(ModKind.Hair, LookClassifier.Refine(new ModTraits(ModKind.Hair, true, [ModKind.Hair], []), detail).Main);
        Assert.Null(LookClassifier.Refine(new ModTraits(ModKind.Hair, true, [ModKind.Hair], []), detail).Detail);
    }

    [Theory]
    [InlineData(107, true, "Emotes/NSFW/Packs")]
    [InlineData(20, true, "Emotes/NSFW/Packs")]
    [InlineData(19, true, "Emotes/NSFW/Mittens/Doggy")]
    [InlineData(107, false, "Emotes/NSFW/Mittens/Doggy")]
    public void Big_packs_go_whole_to_their_folder(int animations, bool apart, string folder)
    {
        List<ModEntry> mods = [new("d", "Doggy pack", "x")];
        var infos = new Dictionary<string, ModInfo> { ["d"] = new("Mittens", "", [], [], ["nsfw"]) };
        var rule = ByPose();
        rule.PacksApart = apart;
        var proposal = Sorter.Propose(mods, new Dictionary<string, ModTraits> { ["d"] = Emote with { Animations = animations } }, [rule],
            new FolderBook([]), infos, new AdultFinder(mods, infos)).Single();
        Assert.Equal((folder, true), (proposal.Target, proposal.Sure));
    }

    [Fact]
    public void Animations_are_counted_once_for_all_races() => Assert.Equal(2, LookClassifier.CountAnimations(
        ["chara/human/c0101/animation/a0001/bt_common/emote/sit.pap", "chara/human/c0201/animation/a0001/bt_common/emote/sit.pap", "chara/a/hug.pap", "chara/a/hug.tmb"]));

    [Fact]
    public void Mods_marked_as_not_nsfw_use_the_normal_rules()
    {
        List<ModEntry> mods = [new("d", "Dance NSFW", "Emotes/NSFW/Dance")];
        var finder = new AdultFinder(mods, new Dictionary<string, ModInfo>(), new HashSet<string> { "d" });
        Assert.Null(finder.Check(mods[0], "Emotes/NSFW"));
        var proposal = Sorter.Propose(mods, mods.ToDictionary(m => m.Directory, _ => Emote), Rules("Emotes/NSFW"), new FolderBook([]), null, finder).Single();
        Assert.Equal(("Emotes", true, false), (proposal.Target, proposal.Sure, proposal.Nsfw));
    }

    [Theory]
    [InlineData("X", true)]
    [InlineData("Emotes/X", true)]
    [InlineData("Emotes/Hug/X", false)]
    public void Several_emotes_can_be_chosen(string path, bool asks)
    {
        var traits = new Dictionary<string, ModTraits> { ["d"] = new(ModKind.Emotes, true, [ModKind.Emotes], ["Hug", "Sit/Doze"]) };
        var proposal = Sorter.Propose([new("d", "X", path)], traits, [new() { Kind = ModKind.Emotes, Folder = "Emotes", FolderPerEmote = true }], new FolderBook([path])).SingleOrDefault();
        Assert.Equal(asks, proposal is not null);
        if (proposal is null) return;
        Assert.Equal(["Emotes/Hug", "Emotes/Sit-Doze"], proposal.Choices);
        Assert.Equal(("Emotes", false), (proposal.Target, proposal.Sure));
    }

    private const string Anim = "chara/human/c0101/animation/a0001/";

    [Theory]
    [InlineData(ModKind.Idles, Anim + "bt_common/emote/pose02_loop.pap", "vfx/x/a.avfx", "sound/a.scd")]
    [InlineData(ModKind.Idles, Anim + "bt_common/resident/idle.pap")]
    [InlineData(ModKind.BattlePoses, Anim + "bt_2bw_emp/resident/idle.pap")]
    [InlineData(ModKind.BattlePoses, Anim + "bt_2km_emp/emote/b_pose01_loop.pap")]
    [InlineData(ModKind.Emotes, Anim + "bt_common/emote/j_pose03_loop.pap")]
    [InlineData(ModKind.Animations, Anim + "bt_common/resident/original.pap")]
    [InlineData(ModKind.Npcs, "chara/monster/m7002/obj/body/b0001/material/v0003/mt_m7002b0001_a.mtrl")]
    [InlineData(ModKind.Music, "music/ex5/bgm_ex5_ban_01.scd", "sound/a.scd")]
    [InlineData(ModKind.Vfx, "vfx/emote_sp/nage_kiss/eff/a.avfx", "sound/lamp.scd")]
    [InlineData(ModKind.Sounds, "sound/voice/vo_emote/7340000.scd")]
    [InlineData(ModKind.World, "bgcommon/hou/a.tex")]
    [InlineData(null, "shader/a.shpk")]
    public void Unknown_mods_get_a_type_from_their_files(ModKind? kind, params string[] files)
    {
        Assert.Equal(kind, FileKinds.Refine(ModTraits.Unknown, files).Main);
        Assert.Equal(ModKind.Hair, FileKinds.Refine(new ModTraits(ModKind.Hair, true, [ModKind.Hair], []), files).Main);
    }

    [Theory]
    [InlineData("X", "BRD", Anim + "bt_2bw_emp/resident/idle.pap")]
    [InlineData("Meisui to Viper's Gift", "NIN", Anim + "bt_common/ability/dgr_ninja/abl001.pap", "vfx/action/ab_dgr006/eff/a.avfx")]
    [InlineData("Replacer For BLM", "BLM", "chara/action/magic/cast.tmb")]
    [InlineData("SCH pack", "SCH", Anim + "bt_common/ability/swl_summon/abl001.pap")]
    [InlineData("Fairy pack", "SCH SMN", Anim + "bt_common/ability/swl_summon/abl001.pap")]
    [InlineData("Both", "BRD RPR", Anim + "bt_2bw_emp/a.pap", Anim + "bt_2km_emp/a.pap")]
    [InlineData("World War", "", "vfx/common/eff/a.avfx")]
    public void Jobs_are_found(string name, string jobs, params string[] files) =>
        Assert.Equal(jobs, string.Join(' ', JobFinder.Find(name, files, []).Select(j => j.Short).Order()));

    [Fact]
    public void Job_can_come_from_the_actions() => Assert.Equal("NIN", JobFinder.Find("X", [], ["Raiton", "Sprint"], a => a == "Raiton" ? "NIN" : null).Single().Short);

    [Fact]
    public void Job_folders_reuse_the_ones_that_exist()
    {
        string? Target(params string[] paths) => Sorter.Propose([new("d", "X", "X")],
            new Dictionary<string, ModTraits> { ["d"] = new(ModKind.Actions, true, [ModKind.Actions], []) { Jobs = [new("NIN", "Ninja")] } },
            [new() { Kind = ModKind.Actions, Folder = "Actions", FolderPerJob = true }], new FolderBook(paths)).Single().Target;
        Assert.Equal("Actions/Ninja", Target());
        Assert.Equal("Actions/NIN", Target("Actions/NIN/a"));
    }

    [Fact]
    public void Missing_types_are_added_in_their_place()
    {
        List<SortRule> rules = [new() { Kind = ModKind.Emotes, AdultOnly = true, Folder = "N" }, new() { Kind = ModKind.Clothes, Folder = "Mine" },
            new() { Kind = ModKind.Face, Folder = "F" }, new() { Kind = ModKind.Interface, Folder = "UI" }];
        SortRule.AddMissing(rules);
        Assert.Empty(SortRule.Missing(rules));
        Assert.Equal(SortRule.Defaults().Select(r => r.Kind), rules.Skip(1).Select(r => r.Kind));
        Assert.Equal("Mine", rules[1].Folder);
    }

    private const string Obj = "chara/human/c0801/obj/", Bones = "chara/human/c0801/skeleton/base/b0001/";

    [Theory]
    [InlineData(ModKind.EarsAndTails, "Cerberus", Obj + "tail/t0002/model/a.mdl", Bones + "a.eid", "vfx/ocn/a.atex")]
    [InlineData(ModKind.EarsAndTails, "Pastel Goth", Obj + "zear/z0001/texture/a.tex")]
    [InlineData(ModKind.EarsAndTails, "Miqo'te Ear Physics", Bones + "phy_c0701b0001.phyb")]
    [InlineData(ModKind.Clothes, "Undies", Obj + "body/b0001/a.mtrl", "chara/equipment/e0000/model/a.mdl")]
    [InlineData(ModKind.Clothes, "thylon", Obj + "body/b0001/a.mtrl", "chara/equipment/e6125/model/a.mdl")]
    [InlineData(ModKind.Emotes, "Claimed", Anim + "bt_common/emote/j_pose02_loop.pap", Bones + "a.phyb", "sound/claimedplaps.scd")]
    [InlineData(ModKind.Body, "Rue+", Obj + "body/b0001/a.mtrl", "chara/equipment/e0279/model/a.mdl", Bones + "a.sklb")]
    [InlineData(ModKind.Body, "Skeleton", Bones + "a.sklb", "chara/xls/bonedeformer/human.pbd")]
    public void Mods_that_only_look_like_bodies(ModKind kind, string name, params string[] files) =>
        Assert.Equal(kind, FileKinds.Refine(new ModTraits(ModKind.Body, true, [ModKind.Body], []), files, name).Main);

    [Fact]
    public void Emote_effects_teleports_and_voices()
    {
        string? EmoteOf(string key) => key == "emote_sp/sp04" ? "Dote" : null;
        var dote = FileKinds.Refine(ModTraits.Unknown, ["vfx/emote_sp/nage_kiss/eff/nk1401_emosp04_c0p.avfx", "sound/lamp.scd"], "Lamp", EmoteOf);
        Assert.Equal(ModKind.Emotes, dote.Main);
        Assert.Equal(["Dote"], dote.Emotes);

        var actions = new ModTraits(ModKind.Actions, true, [ModKind.Actions], []);
        Assert.Equal(ModKind.Animations, FileKinds.Refine(ModTraits.Unknown, ["vfx/common/eff/pop_tlep1t0h.avfx"]).Main);
        Assert.Equal(ModKind.Animations, FileKinds.Refine(actions, ["vfx/common/eff/pop_tlep1t0h.avfx", "chara/action/normal/telepo.tmb"]).Main);
        Assert.Equal(ModKind.Actions, FileKinds.Refine(actions, ["vfx/common/eff/pop_tlep1t0h.avfx", "chara/action/magic/thm_black/mgc002.tmb"]).Main);

        Assert.Equal(ModKind.Sounds, FileKinds.Refine(Emote, ["sound/voice/vo_emote/7340000.scd"]).Main);
        Assert.Equal(ModKind.Weapons, FileKinds.Refine(ModTraits.Unknown, ["chara/weapon/w1816/obj/body/b0002/vfx/eff/vw0002.avfx"]).Main);
    }

    private static Proposal? Sort(string path, ModTraits traits, List<SortRule> rules, string name = "X")
    {
        List<ModEntry> mods = [new("d", name, path)];
        var infos = new Dictionary<string, ModInfo>();
        return Sorter.Propose(mods, new Dictionary<string, ModTraits> { ["d"] = traits }, rules, new FolderBook([path]), infos, new AdultFinder(mods, infos)).SingleOrDefault();
    }

    [Theory]
    [InlineData("X", 6, "Emotes/Packs")]
    [InlineData("Emotes/E1/X", 6, "Emotes/Packs")]
    [InlineData("Emotes/Mine/X", 6, null)]
    [InlineData("X", 5, "Emotes")]
    public void Mods_with_many_emotes_are_packs(string path, int emotes, string? folder)
    {
        var traits = new ModTraits(ModKind.Emotes, true, [ModKind.Emotes], Enumerable.Range(1, emotes).Select(i => $"E{i}").ToList());
        Assert.Equal(folder, Sort(path, traits, [new() { Kind = ModKind.Emotes, Folder = "Emotes", FolderPerEmote = true, PacksApart = true }])?.Target);
    }

    [Fact]
    public void Everything_else_goes_last()
    {
        List<SortRule> rules = [new() { Kind = ModKind.Other, Folder = "Unorganized" }, new() { Kind = ModKind.Emotes, Folder = "Emotes" }];
        Assert.Equal("Emotes", Sort("X", Emote, rules)!.Target);
        Assert.Equal("Emotes", Sort("Unorganized/X", Emote, rules)!.Target);
        Assert.Null(Sort("Unorganized/X", ModTraits.Unknown, rules));
        var loose = Sort("X", ModTraits.Unknown, rules)!;
        Assert.Equal(("Unorganized", true), (loose.Target, loose.Sure));
        Assert.False(Sort("Mine/X", ModTraits.Unknown, rules)!.Sure);
    }

    [Fact]
    public void Clearly_nsfw_animations_use_the_nsfw_rule_whatever_they_change()
    {
        var actions = new ModTraits(ModKind.Actions, false, [ModKind.Actions, ModKind.Emotes], ["Sit"]);
        var rules = Rules("N");
        rules.Add(new() { Kind = ModKind.Actions, Folder = "Actions" });
        var named = Sort("X", actions, rules, "[NSFW lab] X")!;
        Assert.Equal(("N", true), (named.Target, named.Sure));
        Assert.Equal("Actions", Sort("X", actions, rules, "Doggy")!.Target);
        Assert.Equal("N", Sort("X", Emote with { AdultFile = AdultFinder.AdultFile(["sound/claimedplaps.scd"]) }, rules)!.Target);
        Assert.Null(AdultFinder.AdultFile(["sound/document.scd", "vfx/cucumber.avfx", "sound/sexta.scd"]));
    }

    [Theory]
    [InlineData(0, 5f, "ABCD")]
    [InlineData(0, 44f, "BACD")]
    [InlineData(0, 48f, "BCAD")]
    [InlineData(0, 500f, "BCDA")]
    [InlineData(3, -50f, "DABC")]
    [InlineData(3, 25f, "ADBC")]
    public void Dragged_rows_land_where_they_are_dropped(int from, float mouse, string expected)
    {
        var list = "ABCD".ToList();
        ListOrder.Move(list, from, ListOrder.Target(from, ListOrder.Gap([0, 20, 40, 60], 20 - 10, mouse)));
        Assert.Equal(expected, string.Concat(list));
    }

    [Theory]
    [InlineData("[LK] - Oh My Dawg !", "Someone", false, true)]
    [InlineData("Dance", "Kitty LK", false, true)]
    [InlineData("Dance NSFW", "Someone", false, true)] // las palabras no impiden detectar los demás
    [InlineData("Dance NSFW", "Someone", true, false)]
    [InlineData("[LK] NSFW", "Someone", true, true)]
    [InlineData("Walk", "Someone", false, false)]
    [InlineData("Dance", "Lewd Kitty ", true, false)]
    public void Words_add_mods_to_a_nsfw_rule(string name, string author, bool only, bool nsfw)
    {
        List<ModEntry> mods = [new("d", name, "x")];
        var infos = new Dictionary<string, ModInfo> { ["d"] = new(author, "", []) };
        var rules = Rules("N");
        rules[0].Words = ["LK"];
        rules[0].OnlyWords = only;
        var proposal = Sorter.Propose(mods, mods.ToDictionary(m => m.Directory, _ => Emote), rules, new FolderBook([]), infos, new AdultFinder(mods, infos)).Single();
        Assert.Equal((nsfw ? "N" : "Emotes", true), (proposal.Target, proposal.Sure));
    }

    [Fact]
    public void Authors_names_can_be_a_warning() => Assert.True(
        new AdultFinder([], new Dictionary<string, ModInfo> { ["d"] = new("Lewd Kitty", "Exported from VFXEditor", []) }).Check(new("d", "[LK] - Oh My Dawg !", "x"), "N")!.Sure);

    private static string[] Animations(int count, string folder = "bt_common/emote/") => Enumerable.Range(1, count).Select(i => $"{Anim}{folder}x{i}.pap").ToArray();

    [Fact]
    public void Animations_with_props_are_not_clothes()
    {
        ModKind? Kind(ModKind main, ModKind other, params string[] files) =>
            FileKinds.Refine(new ModTraits(main, false, [main, other], ["Sit"]), files).Main;
        const string Dress = "chara/equipment/e6125/model/a.mdl", Ring = "chara/accessory/a0082/model/a.mdl", Shoes = "chara/equipment/e6126/model/a.mdl";
        Assert.Equal(ModKind.Emotes, Kind(ModKind.Accessories, ModKind.Emotes, [.. Animations(30), .. Animations(6, "bt_common/ability/2km_reaper/"), Ring]));
        Assert.Equal(ModKind.Emotes, Kind(ModKind.Clothes, ModKind.Emotes, [.. Animations(1), Ring, Dress]));
        Assert.Equal(ModKind.Clothes, Kind(ModKind.Clothes, ModKind.Emotes, [.. Animations(1), Ring, Dress, Shoes]));
        Assert.Equal(ModKind.Actions, Kind(ModKind.Clothes, ModKind.Actions, [.. Animations(9, "bt_common/ability/2km_reaper/"), Dress]));
        Assert.Equal(ModKind.Clothes, Kind(ModKind.Clothes, ModKind.Emotes, Dress, "sound/a.scd"));
        Assert.Equal(ModKind.Weapons, Kind(ModKind.Weapons, ModKind.Clothes, [.. Animations(3, "bt_2km_emp/resident/")]));
        Assert.Equal(ModKind.Idles, Kind(ModKind.Accessories, ModKind.Accessories, Ring, Anim + "bt_common/emote/pose02_loop.pap"));
    }

    [Theory]
    [InlineData("x")]
    [InlineData("N/Solo/x")] // aunque ya esté dentro
    public void Excluded_words_send_the_mod_to_the_next_rule(string path)
    {
        var rules = Rules("N");
        rules[0].Excluded = ["Wicked Games"];
        Assert.Equal("Emotes", Sort(path, Emote, rules, "[HS] Wicked Games NSFW")!.Target);
        Assert.Equal("N", Sort("x", Emote, rules, "Other NSFW")!.Target);
        Assert.False(rules[0].SameAs(rules[0].Clone() is var copy && copy.Excluded.Remove("Wicked Games") ? copy : rules[0]));
    }

    [Fact]
    public void Rules_always_belong_to_a_preset()
    {
        List<SortRule> mine = [new() { Kind = ModKind.Hair, Folder = "Pelo" }];
        List<RulePreset> presets = [new() { Name = "A", Rules = SortRule.Defaults() }, new() { Name = "B", Rules = [mine[0].Clone()] }];
        Assert.Equal("A", ActivePreset.Find("A", mine, presets));
        Assert.Equal("Sample preset", ActivePreset.Find("Default", mine, presets)); // como se llamaba antes
        Assert.Equal("Sample preset", ActivePreset.Find("Sample preset", mine, presets));
        Assert.Equal("No rules", ActivePreset.Find("No rules", [], presets));
        Assert.Equal("No rules", ActivePreset.Find(null, [], [])); // la primera vez
        Assert.Equal("B", ActivePreset.Find(null, mine, presets));
        Assert.Equal("Sample preset", ActivePreset.Find(null, SortRule.Defaults(), []));
        Assert.Equal(2, presets.Count);

        mine[0].Folder = "Otra";
        presets.Add(new() { Name = "my RULES" });
        Assert.Equal("My rules (2)", ActivePreset.Find("Deleted", mine, presets));
        Assert.True(presets[^1].HasSameRules(mine));
        Assert.False(ActivePreset.NameIsFree("sample PRESET", presets));
    }

    // Con otros saltos de línea, un preset compartido no sería igual al original.
    [Fact]
    public void Default_lists_have_plain_line_breaks()
    {
        Assert.DoesNotContain("\r", FolderWords.DefaultBodies);
        Assert.DoesNotContain("\r", FolderWords.DefaultPoses);
    }

    [Theory]
    [InlineData("Rope dress", ModKind.Clothes, false, "Clothes")]
    [InlineData("Plain dress", ModKind.Clothes, false, "Clothes")] // no hace falta ninguna palabra
    [InlineData("Rope bun", ModKind.Hair, false, "Clothes")] // la palabra suma, sea del tipo que sea
    [InlineData("Plain bun", ModKind.Hair, false, "Hair")]
    [InlineData("Rope bun z", ModKind.Hair, false, "Hair")] // excluir gana
    [InlineData("Rope dress", ModKind.Clothes, true, "Clothes")]
    [InlineData("Plain dress", ModKind.Clothes, true, null)]
    [InlineData("Rope bun", ModKind.Hair, true, "Hair")]
    public void Words_add_mods_to_a_normal_rule(string name, ModKind kind, bool only, string? folder)
    {
        List<SortRule> rules = [new() { Kind = ModKind.Clothes, Folder = "Clothes", Words = ["rope", "gag"], Excluded = ["z"], OnlyWords = only }, new() { Kind = ModKind.Hair, Folder = "Hair" }];
        var mod = new ModEntry("d", name, name);
        var proposal = Assert.Single(Sorter.Propose([mod], new Dictionary<string, ModTraits> { ["d"] = new(kind, true, [kind], []) }, rules, new FolderBook([mod.Path])));
        Assert.Equal(folder, proposal.Target);
        Assert.Equal(folder is not null, proposal.Sure);
    }

    [Fact]
    public void Words_always_limit_a_rule_without_a_type()
    {
        foreach (var kind in new[] { ModKind.Any, ModKind.Other })
            Assert.False(new SortRule { Kind = kind, Folder = "A", Words = ["rope"] }.Matches(new ModText(["Dress"], []), ModTraits.Unknown));
    }

    [Fact]
    public void Rules_from_the_first_version_keep_their_meaning()
    {
        // Así guardaba y compartía las reglas la 0.1.0.0.
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<List<SortRule>>("""[{"Kind":1,"Folder":"A","Words":["x"]},{"Kind":1,"Folder":"A","Words":["x"],"AdultOnly":true},{"Kind":1,"Folder":"B"}]""")!;
        SortRule.KeepOldMeaning(saved);
        Assert.Equal([true, false, false], saved.Select(r => r.OnlyWords));

        var old = RuleCode.Decode(Pack("""{"Name":"A","Rules":[{"Type":"Clothes","Words":["x"],"Folder":"A","OnlyWords":false},{"Type":"Emotes","Adult":true,"Words":["x"],"Folder":"A"}]}"""))!;
        Assert.Equal([true, false], old.Rules.Select(r => r.OnlyWords));
        var mine = new RulePreset { Name = "A", Rules = [new() { Kind = ModKind.Clothes, Folder = "A", Words = ["x"] }, new() { Kind = ModKind.Clothes, Folder = "B", Words = ["x"], OnlyWords = true }] };
        Assert.True(RuleCode.Decode(RuleCode.Encode(mine))!.HasSameRules(mine.Rules));
    }

    [Theory]
    [InlineData("Dress", "rope", "", "A")] // etiqueta del autor
    [InlineData("Dress", "", "Rope", "A")] // etiqueta del jugador
    [InlineData("Dress", "tightrope", "", null)] // solo desde el principio de una palabra
    [InlineData("Dress", "rope", "skip", null)] // etiqueta excluida
    [InlineData("Skip dress", "rope", "", "A")] // las etiquetas no se buscan en el nombre...
    [InlineData("Rope dress", "", "", null)]
    [InlineData("Dress", "word", "", null)] // ...ni las palabras en las etiquetas
    [InlineData("Word dress", "", "", "B")]
    public void Tags_and_words_are_looked_for_apart(string name, string tag, string own, string? folder)
    {
        List<SortRule> rules = [new() { Folder = "A", Tags = ["rope"], ExcludedTags = ["skip"] }, new() { Folder = "B", Words = ["word"] }];
        var mod = new ModEntry("d", name, name);
        var infos = new Dictionary<string, ModInfo> { ["d"] = new("Someone", "", [tag], [], [own]) };
        Assert.Equal(folder, Assert.Single(Sorter.Propose([mod], new Dictionary<string, ModTraits>(), rules, new FolderBook([]), infos)).Target);
    }

    [Theory]
    [InlineData(false, false, "Dress", "", ModKind.Clothes, true)] // suman: no hace falta ninguna
    [InlineData(false, false, "Bun", "t", ModKind.Hair, true)]
    [InlineData(false, false, "W bun", "", ModKind.Hair, true)]
    [InlineData(true, true, "W dress", "t", ModKind.Clothes, true)] // limitan las dos: hacen falta las dos
    [InlineData(true, true, "W dress", "", ModKind.Clothes, false)]
    [InlineData(true, true, "Dress", "t", ModKind.Clothes, false)]
    [InlineData(true, false, "Dress", "t", ModKind.Hair, true)] // una limita el tipo y la otra suma
    [InlineData(true, false, "Dress", "", ModKind.Clothes, false)]
    public void Words_and_tags_each_add_or_limit(bool onlyWords, bool onlyTags, string name, string tag, ModKind kind, bool matches)
    {
        var rule = new SortRule { Kind = ModKind.Clothes, Folder = "A", Words = ["w"], Tags = ["t"], OnlyWords = onlyWords, OnlyTags = onlyTags };
        Assert.Equal(matches, rule.Matches(new ModText([name], [tag]), new ModTraits(kind, true, [kind], [])));

        rule.ExcludedTags = ["z"];
        var copy = rule.Clone();
        Assert.True(copy.SameAs(rule));
        Assert.True(RuleCode.Decode(RuleCode.Encode(new RulePreset { Name = "A", Rules = [rule] }))!.HasSameRules([rule]));
        copy.ExcludedTags.Clear();
        Assert.False(copy.SameAs(rule));
    }

    [Fact]
    public void Tags_count_for_a_nsfw_rule()
    {
        List<SortRule> rules = [new() { Kind = ModKind.Emotes, AdultOnly = true, Folder = "Emotes/NSFW", Tags = ["LK"] }];
        List<ModEntry> mods = [new("d", "Dance", "Dance")];
        var infos = new Dictionary<string, ModInfo> { ["d"] = new("Someone", "", [], [], ["lk"]) };
        var proposal = Assert.Single(Sorter.Propose(mods, new Dictionary<string, ModTraits> { ["d"] = Emote }, rules, new FolderBook([]), infos, new AdultFinder(mods, infos)));
        Assert.True(proposal is { Nsfw: true, Target: "Emotes/NSFW" });
    }

    [Fact]
    public void A_preset_named_like_a_built_in_one_is_kept_with_another_name()
    {
        List<SortRule> mine = [new() { Kind = ModKind.Hair, Folder = "Pelo" }];
        List<RulePreset> presets = [new() { Name = "Sample preset", Rules = [mine[0].Clone()] }];
        Assert.Equal("Sample preset (2)", ActivePreset.Find("Sample preset", mine, presets));
        Assert.True(Assert.Single(presets) is { Name: "Sample preset (2)" } kept && kept.HasSameRules(mine));
        Assert.Null(ActivePreset.BuiltInRules("Sample preset (2)"));
        Assert.Empty(ActivePreset.BuiltInRules("No rules")!);
        Assert.NotEmpty(ActivePreset.BuiltInRules("Sample preset")!);
    }

    [Fact]
    public void Without_rules_every_mod_is_listed_and_the_player_chooses()
    {
        List<ModEntry> mods = [new("a", "Dress", "Dress"), new("b", "Dance", "Emotes/Dance"), new("c", "Odd", "Recent/Odd")];
        var traits = new Dictionary<string, ModTraits> { ["a"] = new(ModKind.Clothes, true, [ModKind.Clothes], []), ["b"] = Emote };
        var proposals = Sorter.Propose(mods, traits, [], new FolderBook(mods.Select(m => m.Path)), new Dictionary<string, ModInfo>(), new AdultFinder(mods, new Dictionary<string, ModInfo>()));
        Assert.Equal(3, proposals.Count);
        Assert.All(proposals, p => Assert.True(p is { Target: null, Sure: false }));
    }
}
