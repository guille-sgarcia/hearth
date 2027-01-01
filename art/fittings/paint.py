"""What a swatch does with each material: the word every model carries, so that the game never has to guess from a name.

wood   takes a wood tone or a paint        cloth  takes a fabric
body   is painted where a piece has neither: a washer's case, a tiled wall, a lamp's glazed foot
none   stays as it is: iron, brass, rubber, glass, stone, paper, leaves, and whatever lies on or in a piece

It goes into the material's glTF extras as hearth_paint. SwatchPaint.cs reads it.
"""
PARTS = {name: part for part, names in {
    'wood': '''BedTimber BenchWood Bookcase_wood CounterWood FloorLampWood GardenTeak HallOak Oak PatioWood SinkWood SofaWood
        TableDark TableWood Timber Walnut WalnutWood WarmWalnut YardPaint armchair_wood coffee_shelf coffee_wood inlay_wood
        loveseat_wood oak oak_deep oak_wood peg_wood pine_wood side_wood sofa_wood tv_wood walnut_wood''',
    'cloth': '''Canvas FloorShade LampShade SofaCloth SofaPipe accent_cloth armchair_cloth armchair_welt back_cloth
        blanket_cloth blanket_stripe_cloth body_cloth clay lamp_linen lamp_shade loveseat_cloth loveseat_welt pad_cloth
        quilt_cloth quilt_seam_cloth runner_cloth runner_stripe_cloth sage satin_cloth seat_cloth shade shade_trim_cloth
        sofa_cloth sofa_welt throw_cloth tl_linen velvet_cloth''',
    'body': 'BathPorcelain BathTile LampCeramic Painted Plastic Porcelain ceramic tangerine_case tl_glaze',
    'none': '''AgedBrass BathChrome BenchDark BottleGreen Brass CastIron Crystal DarkBezel Fixing FloorLampBrass Fringe Gasket
        Glass Glaze Growing Iron LampBrass Laundry Lunch Mist Nickel OvenWindow Paper Porthole Produce Rubber Seal Spines
        Towels WarmPicture WarmStand armchair_brass black_enamel book_cover_blue brass coffee_book coffee_brass coffee_dish
        coffee_page cover_navy dark_glass dark_iron glazed_vase glow_bulb iron_pegs ivory_face lamp_brass lamp_marble leaf
        linen loveseat_brass magazine marble pages side_book side_brass side_page sofa_brass speaker_weave steel tl_brass
        tv_bezel tv_brass tv_screen white_cotton''',
}.items() for name in names.split()}
PARTS['Smoked port'] = 'none'
PARTS['GrillEnamel'] = 'body'
for name in ('BathBrass GrillIron GrillSteel GrillWood GrillCoal Grip Bar Washing Terry Trousers Ivory Leaf Food '
             'Beech Dough Ash Clay Apple Body Lens Bud Card Steel Folded Border Blade Wheel Spine Stem Corn Cotton Clasp').split():
    PARTS[name] = 'none'
WORDS = ('wood', 'cloth', 'body', 'none')
# Nobody owns these, so nobody paints them.
UNPAINTED = ('street', 'vehicle', 'building')


def extras(material, own, model_class):
    """The extras of a material: what the piece said of it (Piece.part), or the table's word."""
    part = own.get(material) or PARTS.get(material)
    if part is None and model_class in UNPAINTED:
        return {}
    if part not in WORDS:
        raise ValueError(f'{material}: say what a swatch does with it, {", ".join(WORDS)}: Piece.part(material, word), or add it to PARTS in paint.py')
    return dict(extras=dict(hearth_paint=part))
