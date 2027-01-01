using System.Collections.Generic;
using System.Linq;

namespace Hearth.Build;

/// <summary>
/// What a swatch does with the materials of the models made before a material could say so itself (<see cref="SwatchPaint"/>):
/// one word for every name, looked up whole. Guessing from a part of the name went wrong both ways: "Cream paint" was
/// kept because "paint" is also a picture, and a stove in sage enamel was cloth because there is a sage linen.
/// A new model never belongs here: its source says the word (art/fittings/paint.py), and the audit holds both to
/// art/fittings/paint-words.json.
/// </summary>
public static class OlderPaint
{
    /// <summary>The word for a material, or null for one nobody has said anything of.</summary>
    public static string? WordOf(string material)
    {
        var name = Plain(material);
        // (A book's cover, a bead or a slip of paper of the study, named by its colour; a house's own rug, by its house.)
        if (name.StartsWith("cloth_#")) return SwatchPaint.None;
        if (name.StartsWith("RugCloth_")) return SwatchPaint.Cloth;
        return Words.GetValueOrDefault(name);
    }

    /// <summary>The name as the model's maker wrote it: the importer turns dots into underscores, and a copied material is numbered.</summary>
    static string Plain(string name)
    {
        name = name.Replace('.', '_');
        return name.Length > 4 && name[^4] == '_' && name[^3..].All(char.IsDigit) ? name[..^4] : name;
    }

    static readonly Dictionary<string, string> Words = new[]
    {
        (SwatchPaint.Wood, """
            ArtFrame; BedWood; BenchWood; BoxWood; ChestPaint; ChestPanel; ChestWood; Cream paint; CupPanel; CupWood; DeskDark; DeskWood;
            FruitWood; Honey oak; KeyBoard; LarderPanel; LarderWood; MirrorFrame; Oak; OakDark; PantryDark; PantryWood; PatioChair_wood;
            PhotoFrame; RackWood; SeatWood; ShoeWood; Walnut; Wood; blue_painted_wood; console_dark; console_wood; cot_band; cot_base;
            cot_knob; cot_rail; cot_spindle; cot_wood; frame_wood; guitar_sides; guitar_top; kick_board; oak; oak_deep; oak_wood; ott_wood;
            pine_wood; shelf_back; shelf_wood; umbrella_wood; wall_oak; wall_rail; wall_wood; walnut; walnut_wood; wood_dark;
            wood_mahogany; wood_oak; wood_spruce; wood_walnut
            """),
        (SwatchPaint.Cloth, """
            BathMat; BedDuvet; BedLinen; Bolster; ClayCloth; DogCushion; Duvet; Fringe; Linen; LinenA; LinenB; LinenC; MatEdge; PendantShade;
            PillowCloth; Piping; Runner; Sage; Sage linen; SageCloth; SconceShade; SeatCloth; ShadeCloth; Terracotta linen; Throw; Towel;
            awning_cloth; awning_edge_cloth; blush; clay; clay_deep; cot_blanket; cot_pillow; curtain_cloth; curtain_hem; fringe_cloth; ivory;
            leather_cognac; linen; lum_band; lum_cloth; ott_cloth; ott_welt; pouf_leather; pouf_stitch; rnd_cloth; rnd_welt; rug; rug_cloth;
            rug_deep_cloth; rug_fringe; rug_pale_cloth; rug_warm_cloth; sage; seat_cloth; sq_cloth; sq_welt; throw_cloth; umbrella_cloth
            """),
        (SwatchPaint.Body, """
            BasketBand; BathDark; BathPorcelain; BathStone; BathTile; BirdGlaze; BowlGlaze; BowlTray; CacheRim; Cachepot; CanMetal; Ceramic;
            ClayGlaze; ClockCase; Cream enamel; GrillEnamel; HangPot; HoodCream; OvenCream; Plinth; Porcelain; Reed; ReelDeep; ReelGreen;
            ScaleFace; SeatPlastic; Terracotta; VaseBand; VaseGlaze; WasherCream; Wax; WingGlaze; celadon_glaze; ceramic; crock_glaze;
            duck_egg_enamel; enamel; fire_plaster; grey_case; indigo_glaze; letterbox_blue; mat_plum; midnight_enamel; ochre_glaze; plant_pot;
            primrose_enamel; sage_enamel; sage_lacquer; sand_glaze; terracotta; wicker
            """),
        (SwatchPaint.None, """
            Amber; Amber glass; Apple; ArtLiner; Ball; BathChrome; BathGlass; BathWater; Beak; BenchMetal; BinBrass; BinDark; BinIron; BirdEye; Bloom;
            BloomCenter; Blush; Bone; BookCover; BookLabel; BottleGreen; BoxLeaf; BoxSoil; BracketIron; Brass; BrassDark; Bread; Bristle; Bulb;
            CanGrip; Candle; CandleBrass; Cavity; ChalkShoe; Citrus; Clear glass; ClockBrass; ClockFace; ClockHand; Cognac; ComputerBody;
            ComputerKeys; ComputerScreen; Cooktop; Copper; Cord; Cork; Cover0; Cover1; Cover2; Cover3; Cover4; CoverLean; CupMetal; CupPull; Dark glass;
            DeskBrass; DeskLeather; Duck; Flame; FlameCore; Foliage; FruitLeaf; FruitStem; Geranium; Glass; GrillBrass; GrillIron; GrillWood;
            HangerBrass; HarborPaint; HatBand; HatFelt; HeatBrass; HeatDark; HeatGlass; HeatIron; Honed stone; HoodCopper; HoodIron;
            HutchInterior; Iron; KeyBrass; Kibble; LarderLoaf; LarderPull; Leaf; LeafA; LeafB; LeafC; LeafDark; Lemon; Loaf; LoafCrust; Meadow;
            MirrorGilt; MirrorGlass; Needle; Orange; OvenBrass; OvenGlass; OvenIron; PageEdge; Pages; PantryPull; Paper; Pear; PendantBrass; Petal;
            PhotoGilt; Plant_kit; Plaster; PlinthRing; PotBloom; PotClay; PotLeaf; PotRim; PotSoil; Pothos; PothosDeep; ReelBrass; ReelHose;
            ReelIron; Rose; Rubber; ScaleGlass; Scarf; SconceBrass; SconceBulb; Seam; ShoeSole; Soap; Soil; SpineBrass; Star; Stem; Succulent;
            SucculentSoil; SucculentTip; Tire; WarmSteel; WarmStone; WasherBrass; WasherIron; Water; Wick; amber_bottle; amber_light; art_blue;
            art_field; art_hill; art_sky; art_sun; black_enamel; blotter; book_cover; book_cover_blue; book_cover_green; book_cover_ochre;
            book_cover_red; bottle_coral; brass; brick_brown; brick_red; bronze; bulb; canvas; clock_face; coal_ember; console_brass; cork;
            cot_mattress; cover_clay; cover_gold; cover_navy; cover_pine; cover_plum; cover_rust; cream; cup_glaze; curtain_brass; dark_glass;
            dark_iron; dry_plume; dry_stalk; easel_painting; field_stone; fire_brass; fire_brick; fire_ember; fire_end; fire_flame; fire_log;
            fire_soot; fire_stone; flag_red; frame_art_mat; frame_brass; glass; glaze; glazed_bowl; glazed_jar; glazed_vase; globe_map;
            globe_paint; green_glass; green_shade; grille; ink; ivory_men; jar_glaze; jar_glaze_blue; jar_glaze_cream; jar_glaze_red;
            label_orange; laptop_screen; leaf; leaf_edge; leaf_stem; leather; leather_dark; letter; letterbox_dark; magnet_red; mane_cloth; marble;
            mat; mat_mark; metal; mirror; monitor_screen; mortar; note_paper; ott_brass; oxblood_leather; page_paper; pages; paper; pencil; petal;
            petal_butter; petal_coral; petal_lavender; pin_photo; plant_bark; plant_leaf; plant_leaf_b; plant_soil; pollen; pony_paint; print;
            print_cream; print_far_sea; print_green; print_mount; print_near_sea; print_ochre; print_plum; print_rust; print_sea; print_sky;
            print_slate; print_sun; print_umber; printer_page; rubber; ruled_paper; saddle_red; sand; sheet; shelf_bowl_mat; shelf_cover_0;
            shelf_cover_1; shelf_cover_2; shelf_cover_3; shelf_cover_4; shelf_cover_5; shelf_cover_6; shelf_cover_7; shelf_cover_8; shelf_page;
            slate_plinth; sleeve_cream; sleeve_rust; sleeve_teal; sneaker_lLace; sneaker_rLace; soap; soil; speaker; speaker_weave; square_dark;
            square_light; steel; stone_cap; stone_top; swing_paint_green; tile_glaze; towel_cloth; toy_ball; toy_blue; toy_green; toy_red; toy_yellow;
            tube_blue; umbrella_steel; umbrella_steel_cap; umbrella_steel_runner; umbrella_steel_stays; umbrella_steel_tip; wall_book_cloth;
            wall_bowl_mat; weight_teal; white_enamel
            """),
    }.SelectMany((group) => group.Item2.Split(';').Select((name) => (Name: string.Join(' ', name.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)), Word: group.Item1)))
        .ToDictionary((entry) => entry.Name, (entry) => entry.Word);
}
