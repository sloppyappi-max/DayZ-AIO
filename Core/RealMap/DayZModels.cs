namespace DayZAIO.Core.RealMap;

/// <summary>A DayZ model the map maker can place, with its size in metres and the height of its centre above the ground.</summary>
public sealed record ModelInfo(string Path, double SizeX, double SizeZ, double Height, double CenterY, string Kind, bool Measured = true, double? Bottom = null)
{
    /// <summary>
    /// How far the model goes into the ground below its ground line (its foundation). CenterY is how high its centre
    /// (the point the map file places) stands above the ground; Bottom is its lowest point from that centre, half its
    /// height down unless measured.
    /// </summary>
    public double Foundation => Math.Max(0, -(CenterY + (Bottom ?? -Height / 2)));
    public double Long => Math.Max(SizeX, SizeZ);
    public double Short => Math.Min(SizeX, SizeZ);
    public double Area => SizeX * SizeZ;
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>A road surface family made of DayZ road pieces (straight 25 m, 12.5 m and 6.25 m parts).</summary>
public sealed record RoadFamily(string Key, string Label, double Width, bool Paved, bool Objects)
{
    public string Piece(string len) => $@"dz\structures\roads\parts\{Key}_{len}.p3d";
}

/// <summary>
/// The DayZ models used for real-world maps. Sizes and centre heights come from Bohemia's DayZ terrain sample
/// (Terrain Builder's own measurements of the vanilla models), so buildings sit on the ground exactly. Buildings
/// measured in game with "Scan DayZ buildings" are added by <see cref="AddMeasured"/>.
/// </summary>
public static class DayZModels
{
    private static ModelInfo K(string path, double sx, double sz, double h, double cy) => new(path, sx, sz, h, cy, KindOf(path));

    public static readonly ModelInfo[] Known =
    {
            K(@"dz\structures\industrial\farms\barn_wood1.p3d", 18.03, 55.17, 10.86, 3.16),
            K(@"dz\structures\industrial\farms\barn_wood2.p3d", 14.14, 26.10, 9.54, 3.11),
            K(@"dz\structures\industrial\harbour\boathouse.p3d", 17.91, 21.27, 17.93, -1.77),
            K(@"dz\structures\industrial\harbour\lighthouse.p3d", 8.14, 8.14, 19.91, 7.96),
            K(@"dz\structures\industrial\power\power_pole_conc4.p3d", 3.84, 0.65, 11.05, 4.53),
            K(@"dz\structures\industrial\power\power_pole_conc4_lamp.p3d", 2.30, 0.64, 11.13, 4.58),
            K(@"dz\structures\industrial\power\power_pole_wood1.p3d", 0.24, 0.51, 9.04, 3.50),
            K(@"dz\structures\industrial\power\power_pole_wood1_lamp.p3d", 0.58, 1.47, 9.00, 3.50),
            K(@"dz\structures\industrial\power\power_pole_wood2.p3d", 3.25, 0.26, 11.06, 4.52),
            K(@"dz\structures\industrial\power\power_pole_wood3.p3d", 3.36, 0.28, 11.36, 4.37),
            K(@"dz\structures\industrial\power\power_transformer_small.p3d", 2.35, 0.91, 9.45, 3.54),
            K(@"dz\structures\industrial\sheds\shed_open_small.p3d", 8.20, 4.29, 6.96, 2.09),
            K(@"dz\structures\military\houses\mil_barracks1.p3d", 18.33, 11.12, 7.90, 1.95),
            K(@"dz\structures\military\houses\mil_barracks2.p3d", 21.46, 8.60, 6.73, 1.37),
            K(@"dz\structures\military\houses\mil_barracks3.p3d", 18.78, 15.12, 7.66, 2.20),
            K(@"dz\structures\military\houses\mil_barracks5.p3d", 32.75, 20.70, 15.62, 5.67),
            K(@"dz\structures\military\houses\mil_barracks_round.p3d", 6.14, 11.28, 4.90, 1.23),
            K(@"dz\structures\military\houses\mil_guardhouse1.p3d", 12.07, 9.17, 5.87, 2.21),
            K(@"dz\structures\military\houses\mil_tower_small.p3d", 3.59, 4.86, 9.54, 3.77),
            K(@"dz\structures\military\airfield\mil_atc_small.p3d", 21.96, 15.18, 24.60, 10.18),
            K(@"dz\structures\military\airfield\airfield_hangar_green.p3d", 31.82, 51.59, 13.71, 5.95),
            K(@"dz\plants\bush\b_prunusspinosa_1s.p3d", 4.06, 4.00, 3.66, 1.47),
            K(@"dz\plants\tree\t_juglansregia_2s.p3d", 17.00, 16.04, 19.76, 7.11),
            K(@"dz\plants\tree\t_juglansregia_3s.p3d", 28.29, 27.69, 26.56, 8.35),
            K(@"dz\plants\tree\t_pinussylvestris_1f.p3d", 3.65, 3.73, 4.85, 1.93),
            K(@"dz\plants\tree\t_pinussylvestris_1s.p3d", 2.15, 2.19, 2.67, 1.13),
            K(@"dz\plants\tree\t_pinussylvestris_2f.p3d", 5.74, 6.03, 23.55, 10.90),
            K(@"dz\plants\tree\t_pinussylvestris_2fb.p3d", 7.75, 7.20, 23.33, 10.89),
            K(@"dz\plants\tree\t_pinussylvestris_2s.p3d", 6.64, 6.76, 19.15, 8.43),
            K(@"dz\plants\tree\t_pinussylvestris_2sb.p3d", 5.99, 6.63, 17.08, 7.68),
            K(@"dz\plants\tree\t_pinussylvestris_3d.p3d", 6.37, 6.38, 19.78, 8.24),
            K(@"dz\plants\tree\t_prunusdomestica_2s.p3d", 9.47, 9.47, 11.09, 5.10),
            K(@"dz\plants\tree\t_pyruscommunis_3s.p3d", 9.85, 9.69, 13.46, 6.28),
            K(@"dz\plants\bush\b_betulahumilis_1s.p3d", 3.09, 3.31, 2.24, 0.85),
            K(@"dz\plants\clutter\p_phragmites.p3d", 4.74, 4.72, 3.44, 0.27),
            K(@"dz\plants\tree\t_pyruscommunis_3sb.p3d", 11.14, 11.16, 15.09, 5.64),
            K(@"dz\plants\tree\t_quercusrobur_3sb.p3d", 24.07, 26.13, 25.09, 9.31),
            K(@"dz\plants\tree\t_sorbus_2s.p3d", 11.95, 12.03, 17.57, 7.12),
            K(@"dz\structures\residential\houses\house_1b01_pub.p3d", 17.86, 23.45, 10.01, 2.94),
            K(@"dz\structures\residential\houses\house_1w02.p3d", 12.62, 14.41, 7.29, 2.40),
            K(@"dz\structures\residential\houses\house_1w03.p3d", 9.05, 18.10, 8.23, 2.74),
            K(@"dz\structures\residential\houses\house_1w04.p3d", 11.72, 19.45, 8.54, 2.73),
            K(@"dz\structures\residential\houses\house_1w05.p3d", 12.89, 16.51, 9.75, 3.20),
            K(@"dz\structures\residential\houses\house_1w09.p3d", 15.73, 10.18, 8.74, 2.53),
            K(@"dz\structures\residential\houses\house_1w11.p3d", 17.26, 14.48, 11.00, 3.35),
            K(@"dz\structures\residential\houses\house_1w12.p3d", 19.65, 20.66, 10.09, 2.92),
            K(@"dz\structures\residential\houses\house_2b04.p3d", 18.75, 21.47, 16.73, 6.17),
            K(@"dz\structures\residential\houses\house_2w01.p3d", 17.05, 19.58, 10.65, 3.23),
            K(@"dz\structures\residential\misc\misc_chickencoop.p3d", 2.20, 3.41, 2.27, 0.75),
            K(@"dz\structures\residential\misc\misc_fountain.p3d", 3.31, 3.41, 1.53, 0.60),
            K(@"dz\structures\residential\misc\misc_hutch.p3d", 4.96, 2.01, 4.08, 0.58),
            K(@"dz\structures\residential\misc\misc_well_pump_yellow.p3d", 2.09, 2.06, 1.50, 0.73),
            K(@"dz\structures\roads\parts\asf3_12.p3d", 7.00, 12.50, 0.00, 0.00),
            K(@"dz\structures\roads\parts\asf3_25.p3d", 7.00, 25.00, 0.00, 0.00),
            K(@"dz\structures\roads\parts\asf3_6.p3d", 7.00, 6.25, 0.00, 0.00),
            K(@"dz\structures\roads\parts\asf3_6konec.p3d", 7.00, 6.25, 0.00, 0.00),
            K(@"dz\structures\roads\parts\mud_12.p3d", 5.38, 12.50, 0.00, 0.00),
            K(@"dz\structures\roads\parts\mud_25.p3d", 5.15, 25.00, 0.00, 0.00),
            K(@"dz\structures\roads\parts\mud_6.p3d", 5.05, 6.25, 0.00, 0.00),
            K(@"dz\structures\roads\parts\mud_6konec.p3d", 5.05, 6.25, 0.00, 0.00),
            K(@"dz\rocks\stone1.p3d", 2.85, 3.19, 2.07, 0.32),
            K(@"dz\rocks\rock_bright_apart1.p3d", 12.79, 13.74, 8.16, 2.56),
            K(@"dz\rocks\rock_bright_apart2.p3d", 9.48, 8.16, 4.87, -0.21),
            K(@"dz\rocks\rock_bright_monolith1.p3d", 18.47, 27.80, 19.47, 7.01),
            K(@"dz\rocks\rock_bright_monolith2.p3d", 10.83, 14.03, 10.10, 1.92),
            K(@"dz\rocks\rock_bright_monolith3.p3d", 9.89, 11.01, 5.39, 1.33),
            K(@"dz\rocks\rock_bright_monolith4.p3d", 7.87, 10.58, 5.15, 1.46),
            K(@"dz\rocks\rock_bright_spike1.p3d", 19.63, 21.96, 27.03, 7.39),
            K(@"dz\rocks\rock_bright_spike2.p3d", 15.63, 14.99, 13.98, 0.50),
            K(@"dz\rocks\rock_bright_wallh2.p3d", 26.21, 70.25, 28.06, 10.13),
            K(@"dz\rocks\rock_bright_wallv.p3d", 43.53, 39.19, 79.25, 21.93),
            K(@"dz\structures\ruins\ruin_church.p3d", 39.88, 24.55, 25.27, 7.99),
            K(@"dz\structures\walls\wall_cbrk_5.p3d", 5.00, 0.58, 2.50, 0.75),
            K(@"dz\structures\walls\wall_cgrylow_5.p3d", 5.00, 0.49, 1.54, 0.27),
            K(@"dz\structures\walls\wall_fenw_7.p3d", 7.05, 0.44, 2.06, 0.03),
            K(@"dz\structures\walls\wall_fenw_7_s.p3d", 7.00, 0.37, 2.06, 0.03),
            K(@"dz\structures\walls\wall_indcnc_4.p3d", 6.00, 0.27, 3.50, 0.75),
            K(@"dz\structures\walls\wall_indcnc_pole.p3d", 0.24, 0.26, 3.50, 0.75),
            K(@"dz\structures\walls\wall_indfnc_3.p3d", 3.00, 0.35, 3.37, 0.69),
            K(@"dz\structures\walls\wall_indfnc_3_hole.p3d", 3.00, 0.70, 3.38, 0.68),
            K(@"dz\structures\walls\wall_indfnc_9.p3d", 10.00, 0.39, 3.37, 0.69),
            K(@"dz\structures\walls\wall_indfnc_pole.p3d", 0.14, 0.32, 3.37, 0.69),
            K(@"dz\structures\walls\wall_indvar1_pole.p3d", 0.69, 0.71, 3.79, 0.74),
            K(@"dz\structures\walls\wall_stone.p3d", 10.57, 2.48, 2.03, 0.13),
            K(@"dz\structures\walls\wall_stoned.p3d", 11.93, 3.74, 1.62, 0.03),
            K(@"dz\structures\walls\wall_vilvar1_6.p3d", 6.00, 0.23, 2.02, 0.01),
            K(@"dz\structures\walls\wall_vilvar1_pole.p3d", 0.20, 0.20, 2.00, 0.00),
            K(@"dz\structures\walls\wall_vilvar2_4.p3d", 4.00, 0.20, 3.01, 0.51),
            K(@"dz\structures\walls\wall_vilvar2_4_2.p3d", 4.00, 0.18, 3.02, 0.51),
            K(@"dz\structures\walls\wall_vilvar2_pole.p3d", 0.26, 0.16, 3.00, 0.50),
            K(@"dz\structures\walls\wall_wood1d_5.p3d", 5.00, 0.15, 1.96, -0.02),
            K(@"dz\structures\walls\wall_wood1d_5_2.p3d", 5.00, 0.14, 1.96, -0.02),
            K(@"dz\structures\walls\wall_wood1_5.p3d", 5.00, 0.11, 1.96, -0.02),
            K(@"dz\structures\walls\wall_wood1_5_2.p3d", 5.00, 0.13, 1.96, -0.02),
            K(@"dz\structures\walls\wall_wood1_5_pole.p3d", 0.16, 0.12, 1.88, -0.06),
            K(@"dz\water\ponds\moss\pond_50x50_moss.p3d", 52.00, 52.00, 0.00, -0.00),
    };

    /// <summary>What a model is, worked out from where it lives in the game files.</summary>
    public static string KindOf(string path)
    {
        var p = path.ToLowerInvariant().Replace('/', '\\');
        string n = System.IO.Path.GetFileNameWithoutExtension(p);
        // every map's plants: dz\plants\, dz\plants_bliss\ (Livonia), dz\plants_sakhal\, dz\plants_takistan\ (Nasdara)
        if (p.Contains(@"\plants"))
        {
            if (p.Contains(@"\tree\") || n.StartsWith("t_"))
                return n.Contains("pinus") || n.Contains("picea") || n.Contains("larix") || n.Contains("abies") || n.Contains("juniperus") || n.Contains("cedrus") ? "conifer" : "leaftree";
            if (p.Contains(@"\bush\") || n.StartsWith("b_")) return "bush";
            if (n.Contains("phragmites") || n.Contains("reed") || n.Contains("typha")) return "reeds";
            return "plant";
        }
        if (p.Contains(@"\rocks\")) return n.StartsWith("stone") ? "stone" : "rock";
        if (p.Contains(@"\roads\")) return "road";
        if (p.Contains(@"\walls\")) return "wall";
        if (p.Contains(@"\water\")) return "pond";
        if (p.Contains(@"\power\")) return n.StartsWith("power_pole") ? "pole" : "power";
        if (n.Contains("lighthouse")) return "lighthouse";
        // ruins and broken versions are never picked for a real, standing building
        if (p.Contains(@"\ruins\") || n.Contains("ruin") || n.Contains("destroyed") || n.Contains("collapsed") || n.Contains("broken") || n.EndsWith("_dam")) return "ruin";
        if (p.Contains(@"\misc\")) return "prop";
        if (n.Contains("hangar") || n.Contains("aircraftshelter")) return "hangar";
        if (n.Contains("atc") || n.Contains("tower_small") || n.Contains("guardtower")) return "tower";
        if (p.Contains(@"\military\")) return "military";
        if (p.Contains(@"\churches\") || n.Contains("chapel")) return "church";
        if (p.Contains(@"\houseblocks\") || p.Contains(@"\tenements\") || n == "hotel") return "apartment";
        if (p.Contains(@"\offices\")) return "office";
        if (p.Contains(@"\stores\") || n.Contains("fuelstation_build")) return "shop";
        if (p.Contains(@"\schools\")) return "school";
        if (p.Contains(@"\medical\")) return "hospital";
        if (p.Contains(@"\police\") || p.Contains(@"\firedep\")) return "civic";
        if (p.Contains(@"\sheds\") && p.Contains(@"\residential\")) return "shed";
        if (n.StartsWith("shed_open_small")) return "shed";
        if (p.Contains(@"\garages\")) return "garage";
        if (p.Contains(@"\farms\")) return "farm";
        if (p.Contains(@"\camps\")) return "house";
        if (p.Contains(@"\industrial\") || p.Contains(@"\sawmills\")) return "industrial";
        if (p.Contains(@"\houses\")) return "house";
        return "other";
    }

    // ------------------------------------------------------------------ roads
    public static readonly RoadFamily[] Roads =
    {
        new("asf1", "Main road (wide asphalt)", 10.0, true, true),
        new("asf2", "Road (asphalt)", 8.5, true, true),
        new("asf3", "Small road (asphalt)", 7.0, true, true),
        new("city", "Town street", 8.0, true, true),
        new("grav", "Gravel road", 6.0, false, true),
        new("mud", "Dirt road", 5.2, false, true),
        new("path", "Trail", 2.2, false, false),
    };

    public static RoadFamily Road(string key) => Roads.First(r => r.Key == key);

    /// <summary>Picks the road family for an OpenStreetMap way, or null if it isn't a road or trail.</summary>
    public static RoadFamily? RoadFor(IReadOnlyDictionary<string, string> tags, bool inTown)
    {
        if (!tags.TryGetValue("highway", out var h)) return null;
        tags.TryGetValue("surface", out var surface);
        tags.TryGetValue("tracktype", out var tt);
        bool unpaved = surface is "unpaved" or "gravel" or "fine_gravel" or "dirt" or "earth" or "ground" or "grass" or "mud" or "sand" or "compacted" or "pebblestone" or "woodchips";
        switch (h)
        {
            case "motorway": case "trunk": case "primary": case "motorway_link": case "trunk_link": case "primary_link":
                return Road("asf1");
            case "secondary": case "secondary_link":
                return Road("asf2");
            case "tertiary": case "tertiary_link": case "unclassified": case "road":
                return unpaved ? Road("grav") : Road(inTown ? "city" : "asf3");
            case "residential": case "living_street": case "pedestrian": case "service":
                if (unpaved) return Road("grav");
                return Road(inTown ? "city" : "asf3");
            case "track":
                return tt is "grade1" ? Road("grav") : Road("mud");
            case "path": case "footway": case "bridleway": case "cycleway": case "steps":
                return Road("path");
            default:
                return null;
        }
    }

    // ------------------------------------------------------------------ nature
    public static readonly string[] Conifers =
    {
        @"dz\plants\tree\t_pinussylvestris_2s.p3d", @"dz\plants\tree\t_pinussylvestris_2sb.p3d", @"dz\plants\tree\t_pinussylvestris_2f.p3d",
        @"dz\plants\tree\t_pinussylvestris_2fb.p3d", @"dz\plants\tree\t_pinussylvestris_3d.p3d",
    };
    public static readonly string[] YoungConifers = { @"dz\plants\tree\t_pinussylvestris_1f.p3d", @"dz\plants\tree\t_pinussylvestris_1s.p3d" };
    public static readonly string[] LeafTrees =
    {
        @"dz\plants\tree\t_quercusrobur_3sb.p3d", @"dz\plants\tree\t_juglansregia_2s.p3d", @"dz\plants\tree\t_sorbus_2s.p3d",
        @"dz\plants\tree\t_pyruscommunis_3sb.p3d", @"dz\plants\tree\t_juglansregia_3s.p3d",
    };
    public static readonly string[] OrchardTrees = { @"dz\plants\tree\t_prunusdomestica_2s.p3d", @"dz\plants\tree\t_pyruscommunis_3s.p3d" };
    public static readonly string[] Bushes = { @"dz\plants\bush\b_prunusspinosa_1s.p3d", @"dz\plants\bush\b_betulahumilis_1s.p3d" };
    public const string Reeds = @"dz\plants\clutter\p_phragmites.p3d";
    public static readonly string[] Rocks = { @"dz\rocks\rock_bright_apart1.p3d", @"dz\rocks\rock_bright_apart2.p3d", @"dz\rocks\rock_bright_monolith3.p3d", @"dz\rocks\rock_bright_monolith4.p3d" };
    public const string Pond = @"dz\water\ponds\moss\pond_50x50_moss.p3d";

    // ------------------------------------------------------------------ walls, fences, poles
    public static (string Piece, double Length) WallFor(IReadOnlyDictionary<string, string> tags, string landuse)
    {
        tags.TryGetValue("barrier", out var b);
        tags.TryGetValue("material", out var m);
        tags.TryGetValue("fence_type", out var ft);
        return b switch
        {
            "city_wall" => (@"dz\structures\walls\wall_stone.p3d", 10.57),
            "retaining_wall" => (@"dz\structures\walls\wall_cgrylow_5.p3d", 5.0),
            "wall" when m is "stone" => (@"dz\structures\walls\wall_stone.p3d", 10.57),
            "wall" when landuse is "industrial" or "military" or "railway" => (@"dz\structures\walls\wall_indcnc_4.p3d", 6.0),
            "wall" => (@"dz\structures\walls\wall_cbrk_5.p3d", 5.0),
            "fence" when ft is "chain_link" or "metal" or "railing" || landuse is "industrial" or "military" or "railway" or "commercial" => (@"dz\structures\walls\wall_indfnc_9.p3d", 10.0),
            "fence" when ft is "wood" or "split_rail" or "pales" => (@"dz\structures\walls\wall_wood1_5.p3d", 5.0),
            "fence" => (@"dz\structures\walls\wall_vilvar1_6.p3d", 6.0),
            "guard_rail" => (@"dz\structures\walls\wall_cgrylow_5.p3d", 5.0),
            _ => ("", 0),
        };
    }

    public const string PoleWood = @"dz\structures\industrial\power\power_pole_wood2.p3d";
    public const string PoleConcrete = @"dz\structures\industrial\power\power_pole_conc4.p3d";

    // ------------------------------------------------------------------ buildings
    /// <summary>Buildings worth measuring in game (they have no sizes in the sample). Paths are the game's own.</summary>
    public static readonly string[] ScanList =
    {
        @"dz\structures\residential\firedep\city_firestation.p3d",
        @"dz\structures\residential\houseblocks\houseblock_1f1.p3d",
        @"dz\structures\residential\houseblocks\houseblock_1f2.p3d",
        @"dz\structures\residential\houseblocks\houseblock_1f3.p3d",
        @"dz\structures\residential\houseblocks\houseblock_1f4.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f1.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f2.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f3.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f4.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f5.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f6.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f7.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f8.p3d",
        @"dz\structures\residential\houseblocks\houseblock_2f9.p3d",
        @"dz\structures\residential\houseblocks\houseblock_3f1.p3d",
        @"dz\structures\residential\houseblocks\houseblock_3f2.p3d",
        @"dz\structures\residential\houseblocks\houseblock_5f.p3d",
        @"dz\structures\residential\stores\city_stand_fastfood.p3d",
        @"dz\structures\residential\stores\city_stand_grocery.p3d",
        @"dz\structures\residential\stores\city_stand_news1.p3d",
        @"dz\structures\residential\stores\city_stand_news2.p3d",
        @"dz\structures\residential\houses\house_1b01_pub.p3d",
        @"dz\structures\residential\houses\house_1w01.p3d",
        @"dz\structures\residential\houses\house_1w02.p3d",
        @"dz\structures\residential\houses\house_1w03.p3d",
        @"dz\structures\residential\houses\house_1w04.p3d",
        @"dz\structures\residential\houses\house_1w05.p3d",
        @"dz\structures\residential\houses\house_1w06.p3d",
        @"dz\structures\residential\houses\house_1w07.p3d",
        @"dz\structures\residential\houses\house_1w08.p3d",
        @"dz\structures\residential\houses\house_1w09.p3d",
        @"dz\structures\residential\houses\house_1w10.p3d",
        @"dz\structures\residential\houses\house_1w11.p3d",
        @"dz\structures\residential\houses\house_1w12.p3d",
        @"dz\structures\residential\houses\house_2b01.p3d",
        @"dz\structures\residential\houses\house_2b02.p3d",
        @"dz\structures\residential\houses\house_2b03.p3d",
        @"dz\structures\residential\houses\house_2b04.p3d",
        @"dz\structures\residential\houses\house_2w01.p3d",
        @"dz\structures\residential\houses\house_2w02.p3d",
        @"dz\structures\residential\houses\house_2w03.p3d",
        @"dz\structures\residential\houses\house_2w04.p3d",
        @"dz\structures\residential\houses\village_pub.p3d",
        @"dz\structures\residential\medical\city_hospital.p3d",
        @"dz\structures\residential\medical\village_healthcare.p3d",
        @"dz\structures\residential\offices\office1.p3d",
        @"dz\structures\residential\offices\office2.p3d",
        @"dz\structures\residential\offices\office_municipal1.p3d",
        @"dz\structures\residential\offices\office_municipal2.p3d",
        @"dz\structures\residential\police\city_policestation.p3d",
        @"dz\structures\residential\police\village_policestation.p3d",
        @"dz\structures\residential\schools\city_school.p3d",
        @"dz\structures\residential\sheds\shed_m1.p3d",
        @"dz\structures\residential\sheds\shed_m2.p3d",
        @"dz\structures\residential\sheds\shed_m3.p3d",
        @"dz\structures\residential\sheds\shed_m4.p3d",
        @"dz\structures\residential\sheds\shed_w1.p3d",
        @"dz\structures\residential\sheds\shed_w2.p3d",
        @"dz\structures\residential\sheds\shed_w3.p3d",
        @"dz\structures\residential\sheds\shed_w4.p3d",
        @"dz\structures\residential\sheds\shed_w5.p3d",
        @"dz\structures\residential\sheds\shed_w6.p3d",
        @"dz\structures\residential\stores\city_store.p3d",
        @"dz\structures\residential\stores\village_store.p3d",
        @"dz\structures\residential\tenements\tenement_big.p3d",
        @"dz\structures\residential\tenements\tenement_small.p3d",
        @"dz\structures\industrial\farms\barn_brick1.p3d",
        @"dz\structures\industrial\farms\barn_brick2.p3d",
        @"dz\structures\industrial\farms\barn_metal_big.p3d",
        @"dz\structures\industrial\farms\barn_wood1.p3d",
        @"dz\structures\industrial\farms\barn_wood2.p3d",
        @"dz\structures\industrial\farms\farm_cowsheda.p3d",
        @"dz\structures\industrial\farms\farm_cowshedb.p3d",
        @"dz\structures\industrial\farms\farm_cowshedc.p3d",
        @"dz\structures\industrial\garages\garage_big.p3d",
        @"dz\structures\industrial\garages\garage_office.p3d",
        @"dz\structures\industrial\garages\garage_row_big.p3d",
        @"dz\structures\industrial\garages\garage_row_small.p3d",
        @"dz\structures\industrial\garages\garage_small.p3d",
        @"dz\structures\industrial\houses\factory_lathes.p3d",
        @"dz\structures\industrial\houses\factory_small.p3d",
        @"dz\structures\industrial\houses\guardhouse.p3d",
        @"dz\structures\industrial\houses\repair_center.p3d",
        @"dz\structures\industrial\houses\workshop1.p3d",
        @"dz\structures\industrial\houses\workshop2.p3d",
        @"dz\structures\industrial\houses\workshop3.p3d",
        @"dz\structures\industrial\houses\workshop4.p3d",
        @"dz\structures\industrial\houses\workshop5.p3d",
        @"dz\structures\industrial\houses\workshop_box.p3d",
        @"dz\structures\industrial\sawmills\sawmill_building.p3d",
        @"dz\structures\industrial\sheds\shed_closed.p3d",
        @"dz\structures\industrial\sheds\shed_open_big.p3d",
        @"dz\structures\military\houses\mil_barracks1.p3d",
        @"dz\structures\military\houses\mil_barracks2.p3d",
        @"dz\structures\military\houses\mil_barracks3.p3d",
        @"dz\structures\military\houses\mil_barracks4.p3d",
        @"dz\structures\military\houses\mil_barracks5.p3d",
        @"dz\structures\military\houses\mil_barracks_round.p3d",
        @"dz\structures\military\houses\mil_guardhouse1.p3d",
        @"dz\structures\military\houses\mil_guardhouse2.p3d",
        @"dz\structures\military\houses\mil_guardtower.p3d",
        @"dz\structures\military\houses\mil_tower_small.p3d",
        @"dz\structures\military\tisy\tisy_hq.p3d",
        @"dz\structures\military\airfield\mil_atc_big.p3d",
        @"dz\structures\military\houses\mil_barracks6.p3d",
        @"dz\structures\military\tisy\tisy_barracks.p3d",
        @"dz\structures\military\airfield\mil_airfield_hq.p3d",
        @"dz\structures\military\airfield\mil_atc_small.p3d",
        @"dz\structures\military\airfield\airfield_hangar_green.p3d",
        @"dz\structures\military\airfield\airfield_servicehangar_l.p3d",
        @"dz\structures\military\airfield\airfield_servicehangar_r.p3d",
        @"dz\structures\specific\camps\camp_house_brown.p3d",
        @"dz\structures\specific\camps\camp_house_red.p3d",
        @"dz\structures\specific\camps\camp_house_white.p3d",
        @"dz\structures\specific\churches\chapel.p3d",
        @"dz\structures\specific\churches\church1_yellow.p3d",
        @"dz\structures\specific\churches\church3.p3d",
        @"dz\structures\specific\fuelstation\fuelstation_build.p3d",
        @"dz\structures\specific\hotel\hotel.p3d",
        @"dz\structures\ruins\ruin_church.p3d",
        @"dz\structures\ruins\ruin_houseblock_total.p3d",
        @"dz\structures\ruins\ruin_house_total.p3d",
    };

    private static readonly Dictionary<string, ModelInfo> Extra = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds buildings measured in game (see the "Scan DayZ buildings" step).</summary>
    public static void AddMeasured(IEnumerable<ModelInfo> models)
    {
        lock (Extra)
            foreach (var m in models)
                if (m.SizeX > 0.5 && m.SizeZ > 0.5 && m.Height > 0.5 && !KnownByPath.ContainsKey(m.Path))
                    Extra[m.Path] = m with { Kind = KindOf(m.Path) };
    }

    public static void ClearMeasured()
    {
        lock (Extra) { Extra.Clear(); Classes.Clear(); PropList.Clear(); PlantList.Clear(); DressingList.Clear(); DressingOf.Clear(); ScannedWorlds = new(); OldScan = false; }
    }

    /// <summary>
    /// Which DayZ map's set of models a model comes from: chernarus (dz\structures\, dz\plants\...), livonia
    /// (_bliss), sakhal (_sakhal), nasdara (_takistan, Bohemia's Takistan-style set made for Nasdara) or mod.
    /// </summary>
    public static string SetOf(string path)
    {
        var p = path.ToLowerInvariant().Replace('/', '\\');
        if (p.Contains("_bliss\\")) return "livonia";
        if (p.Contains("_sakhal\\")) return "sakhal";
        if (p.Contains("_takistan\\") || p.Contains("_nasdara\\")) return "nasdara";
        return p.StartsWith("dz\\") ? "chernarus" : "mod";
    }

    public static string SetTitle(string set) => set switch
    {
        "chernarus" => "Chernarus", "livonia" => "Livonia", "sakhal" => "Sakhal", "nasdara" => "Nasdara (Takistan style)", _ => "Mods",
    };

    /// <summary>The maps the saved scan looked at (chernarusplus, enoch, sakhal...).</summary>
    public static List<string> ScannedWorlds { get; set; } = new();

    private static readonly List<ScannedNear> DressingList = new();
    private static readonly Dictionary<string, List<List<ScannedNear>>> DressingOf = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What Bohemia placed around buildings on its maps (see <see cref="ScannedNear"/>).</summary>
    public static void SetDressing(IEnumerable<ScannedNear> near)
    {
        lock (Extra)
        {
            DressingList.Clear(); DressingOf.Clear();
            DressingList.AddRange(near);
            foreach (var g in DressingList.GroupBy(d => (d.Building.ToLowerInvariant(), d.World, d.Set)))
            {
                if (!DressingOf.TryGetValue(g.Key.Item1, out var l)) DressingOf[g.Key.Item1] = l = new();
                l.Add(g.ToList());
            }
        }
    }

    /// <summary>The sets of things Bohemia placed around a building model (one set per place it stands), or none.</summary>
    public static List<List<ScannedNear>> DressingFor(string building)
    {
        lock (Extra) return DressingOf.TryGetValue(building, out var l) ? l.ToList() : new();
    }

    /// <summary>Every building model that has things around it in the scan.</summary>
    public static List<string> DressedBuildings() { lock (Extra) return DressingOf.Keys.ToList(); }

    public static int DressingCount { get { lock (Extra) return DressingList.Count; } }

    private static readonly Dictionary<string, ModelInfo> PlantList = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Trees, bushes and plants seen on the scanned maps, with their size and how deep Bohemia stands them in the
    /// ground (the middle of the heights found).
    /// </summary>
    public static void SetPlants(IEnumerable<ScannedPlant> plants)
    {
        lock (Extra)
        {
            PlantList.Clear();
            foreach (var g in plants.GroupBy(p => p.Model, StringComparer.OrdinalIgnoreCase))
            {
                var dys = g.Select(p => p.Dy).OrderBy(d => d).ToList();
                var p = g.First();
                double sx = p.MaxX - p.MinX, sz = p.MaxZ - p.MinZ, h = p.MaxY - p.MinY;
                string kind = KindOf(p.Model);
                if (h < 0.3 || sx > 60 || sz > 60 || h > 60 || kind is not ("conifer" or "leaftree" or "bush" or "reeds" or "plant")) continue;
                if (KnownByPath.ContainsKey(p.Model)) continue;
                PlantList[p.Model] = new ModelInfo(p.Model, Math.Round(sx, 2), Math.Round(sz, 2), Math.Round(h, 2), Math.Round(dys[dys.Count / 2], 2), kind, Bottom: Math.Round(p.MinY, 2));
            }
        }
    }

    private static readonly string[] NotACar = { "mi8", "uh1", "heli", "train", "wagon", "loco", "boat", "ship", "plane", "c130", "an2", "tank", "t72", "bmp", "brdm", "caravan", "trailer" };

    /// <summary>
    /// Car, van, truck and bus wrecks Bohemia placed on its maps (from what the scan found around buildings), with
    /// their size and how high Bohemia stands them: the middle of the heights found. Smallest first.
    /// </summary>
    public static List<ModelInfo> Wrecks()
    {
        lock (Extra)
            return DressingList.Where(d => d.Model.Contains(@"\wrecks\", StringComparison.OrdinalIgnoreCase))
                .GroupBy(d => d.Model, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var d = g.First();
                    var dys = g.Select(x => x.Dy).OrderBy(v => v).ToList();
                    double sx = 2 * Math.Max(-d.MinX, d.MaxX), sz = 2 * Math.Max(-d.MinZ, d.MaxZ);
                    return new ModelInfo(d.Model, Math.Round(sx, 2), Math.Round(sz, 2), Math.Round(d.MaxY - d.MinY, 2), Math.Round(dys[dys.Count / 2], 2), "wreck", Bottom: Math.Round(d.MinY, 2));
                })
                .Where(m => !NotACar.Any(m.Name.ToLowerInvariant().Contains) && m.Long is >= 3 and <= 13 && m.Short is >= 1.3 and <= 3.6 && m.Height is > 0.8 and < 5)
                .OrderBy(m => m.Area).ToList();
    }

    /// <summary>The plants from the scan.</summary>
    public static List<ModelInfo> ScannedPlants() { lock (Extra) return PlantList.Values.ToList(); }

    /// <summary>The saved scan is from before buildings' ground lines were measured: it has to be done again.</summary>
    public static bool OldScan { get; set; }

    private static readonly List<ModelInfo> PropList = new();

    /// <summary>What kind of small town thing a model is, from its file name, or null when it isn't one.</summary>
    public static string? PropKind(string file)
    {
        var n = file.ToLowerInvariant();
        if (n.Contains("busstop") || n.Contains("bus_stop")) return "busstop";
        if (n.Contains("bench")) return "bench";
        if (n.Contains("playground") || n.Contains("carousel") || n.Contains("swing") || n.Contains("seesaw") || n.Contains("sandbox") || n.Contains("climbing")) return "playground";
        if (n.Contains("fuelstation_feed") || n.Contains("fuel_pump") || n.Contains("fuelpump")) return "fuelpump";
        if (n.Contains("lamp") && !n.Contains("power_pole")) return "lamp";
        if (n.Contains("dumpster") || n.Contains("garbage") || n.Contains("containerbin") || n.Contains("trash")) return "bin";
        return null;
    }

    /// <summary>Adds the town things found by the scan (see <see cref="PropKind"/>).</summary>
    public static void AddProps(IEnumerable<ModelInfo> props) { lock (Extra) PropList.AddRange(props); }

    /// <summary>Town things of one kind found by the scan, smallest first.</summary>
    public static List<ModelInfo> PropsOf(string kind) { lock (Extra) return PropList.Where(m => m.Kind == kind).OrderBy(m => m.Area).ToList(); }

    private static readonly Dictionary<string, List<string>> Classes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Class names of models, as found by the building scan (several classes can share a model).</summary>
    public static void SetClasses(IEnumerable<(string Model, string Class)> pairs)
    {
        lock (Extra)
            foreach (var (m, c) in pairs)
            {
                if (!Classes.TryGetValue(m, out var l)) Classes[m] = l = new();
                if (!l.Contains(c, StringComparer.OrdinalIgnoreCase)) l.Add(c);
            }
    }

    /// <summary>DayZ class names a model is known by (from the building scan), plus Land_ and its file name.</summary>
    public static List<string> ClassesFor(string model)
    {
        var l = new List<string>();
        lock (Extra) if (Classes.TryGetValue(model, out var c)) l.AddRange(c);
        var guess = "Land_" + System.IO.Path.GetFileNameWithoutExtension(model.Replace('\\', '/'));
        if (!l.Contains(guess, StringComparer.OrdinalIgnoreCase)) l.Add(guess);
        return l;
    }

    public static int MeasuredCount { get { lock (Extra) return Extra.Count; } }

    private static readonly Dictionary<string, ModelInfo> KnownByPath = Known.ToDictionary(m => m.Path, StringComparer.OrdinalIgnoreCase);

    public static ModelInfo? Find(string path)
    {
        if (KnownByPath.TryGetValue(path, out var k)) return k;
        lock (Extra)
            return Extra.TryGetValue(path, out var e) ? e : PlantList.TryGetValue(path, out var pl) ? pl
                : PropList.FirstOrDefault(m => m.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly HashSet<string> BuildingKinds = new() { "house", "apartment", "office", "shop", "school", "hospital", "civic", "shed", "garage", "farm", "industrial", "church", "military", "hangar", "tower", "ruin", "lighthouse" };

    /// <summary>Whether a model is a building (by where it lives in the game files): the kind with loot spots and infected around it.</summary>
    public static bool IsBuilding(string path) => BuildingKinds.Contains(KindOf(path));

    /// <summary>Every model with known sizes: the ones that come with the app and the buildings measured in game.</summary>
    public static List<ModelInfo> All()
    {
        var list = Known.ToList();
        lock (Extra) { list.AddRange(Extra.Values); list.AddRange(PlantList.Values); list.AddRange(PropList.Where(p => !Extra.ContainsKey(p.Path))); }
        return list.GroupBy(m => m.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    /// <summary>Every building model with known sizes.</summary>
    public static List<ModelInfo> Buildings()
    {
        var list = Known.Where(m => BuildingKinds.Contains(m.Kind) && m.Path.Contains(@"\structures\")).ToList();
        lock (Extra) list.AddRange(Extra.Values.Where(m => BuildingKinds.Contains(m.Kind)));
        return list;
    }
}
