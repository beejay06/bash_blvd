namespace BashBlvd.Race;

/// <summary>Which machine a rider is on. All of them ride the same; only the look differs.</summary>
public enum VehicleKind
{
	/// <summary>Facepunch's "Motorbike A" model (from the Rust collection on sbox.game).</summary>
	MotorbikeA,
	/// <summary>Our own chopper built from shapes, painted in the rider's colour.</summary>
	Chopper,
	/// <summary>The user's own street motorcycle model (models/bike_standard).</summary>
	StreetBike,
	/// <summary>The user's two-seat go-kart (models/vehicles/go_kart); the rider drives from the left seat.</summary>
	GoKart,
	/// <summary>The user's ATV / 4-wheeler (models/vehicles/atv).</summary>
	Atv,
}

/// <summary>The groups of clothing you pick from on the garage screen.</summary>
public enum OutfitSlot
{
	Hair,
	FacialHair,
	Headwear,
	Top,
	Bottoms,
	Shoes,
	Gloves,
}

/// <summary>
/// What a human rider picked on the garage screen before the race: man or woman, face, skin tone,
/// clothes (with colours) and vehicle, plus whether they've pressed Start. Lives on each player's bike
/// and is set by that player's game, so everyone sees everyone's picks.
///
/// People and clothes are s&box's own realistic humans (models/citizen_human/human.vmdl) and the
/// clothing made for them. Computer riders don't have this component; they get a fixed look from
/// their name (see <see cref="RiderLook.ForComputer"/>).
/// </summary>
[Title( "Rider Loadout" ), Category( "Bash Blvd/Race" ), Icon( "checkroom" )]
public sealed class RiderLoadout : Component
{
	[Sync] public bool Female { get; set; }

	/// <summary>Which face (0-based, among the faces for <see cref="Female"/>).</summary>
	[Sync] public int Face { get; set; }

	/// <summary>Which skin tone (0-based, among the tones for <see cref="Female"/>).</summary>
	[Sync] public int Skin { get; set; }

	/// <summary>Clothing, separated by ';'. Each entry is a clothing file name, optionally "#colour".</summary>
	[Sync] public string Outfit { get; set; } = "";

	[Sync] public VehicleKind Vehicle { get; set; } = VehicleKind.MotorbikeA;

	/// <summary>Bike paint: an index into <see cref="RiderLook.Paints"/> (0 = the bike's own colours).</summary>
	[Sync] public int Paint { get; set; }

	/// <summary>Motorcycle helmet: an index into <see cref="RiderLook.Helmets"/> (0 = none).</summary>
	[Sync] public int Helmet { get; set; }

	/// <summary>Pressed Start on the garage screen.</summary>
	[Sync] public bool Ready { get; set; }

	public RiderLook Look => new( Female, Face, Skin, Outfit, Vehicle, Paint, Helmet );

	// ------------------------------------------------------------------ changing picks

	public void SetFemale( bool female )
	{
		if ( Female == female ) return;
		Female = female;
		Face = 0;
		Skin = 0;
		// Drop anything the other body can't wear, and give a fresh hairstyle.
		var items = RiderLook.ParseEntries( Outfit )
			.Where( e => RiderLook.SlotOf( e.Item ) != OutfitSlot.Hair && RiderLook.Allowed( e.Item, female ) )
			.ToList();
		var hair = RiderLook.Choices( OutfitSlot.Hair, female ).Skip( 1 ).FirstOrDefault();
		if ( hair is not null ) items.Add( (hair, 0) );
		Outfit = RiderLook.Join( items );
	}

	public void CycleFace( int step ) => Face = Wrap( Face + step, RiderLook.FaceCount( Female ) );
	public void CycleSkin( int step ) => Skin = Wrap( Skin + step, RiderLook.SkinCount( Female ) );
	public void CyclePaint( int step ) => Paint = Wrap( Paint + step, RiderLook.Paints.Length );
	public void CycleHelmet( int step ) => Helmet = Wrap( Helmet + step, RiderLook.Helmets.Length );
	public void CycleVehicle( int step ) => Vehicle = (VehicleKind)Wrap( (int)Vehicle + step, Enum.GetValues<VehicleKind>().Length );

	public Clothing Get( OutfitSlot slot ) => Entry( slot ).Item;
	public int ColourOf( OutfitSlot slot ) => Entry( slot ).Colour;

	private (Clothing Item, int Colour) Entry( OutfitSlot slot ) =>
		RiderLook.ParseEntries( Outfit ).FirstOrDefault( e => RiderLook.SlotOf( e.Item ) == slot );

	/// <summary>Wear <paramref name="item"/> in <paramref name="slot"/> (null = nothing there), keeping its colour pick.</summary>
	public void Set( OutfitSlot slot, Clothing item, int? colour = null )
	{
		var old = Entry( slot );
		var items = RiderLook.ParseEntries( Outfit ).Where( e => RiderLook.SlotOf( e.Item ) != slot ).ToList();
		if ( item is not null ) items.Add( (item, colour ?? old.Colour) );
		Outfit = RiderLook.Join( items );
	}

	/// <summary>Step <paramref name="slot"/> to the next/previous choice for this body.</summary>
	public void Cycle( OutfitSlot slot, int step )
	{
		var choices = RiderLook.Choices( slot, Female );
		int i = Wrap( choices.IndexOf( Get( slot ) ) + step, choices.Count );
		Set( slot, choices[i] );
	}

	/// <summary>Step the colour of what's worn in <paramref name="slot"/>.</summary>
	public void CycleColour( OutfitSlot slot, int step )
	{
		var item = Get( slot );
		if ( item is null ) return;
		Set( slot, item, Wrap( ColourOf( slot ) + step, RiderLook.ColourCount( item ) ) );
	}

	private static int Wrap( int i, int n ) => n <= 0 ? 0 : ((i % n) + n) % n;

	// ------------------------------------------------------------------ remembering

	/// <summary>Your last picks, so the garage screen starts where you left off (until the game is closed).</summary>
	public static RiderLook? LastPicked { get; set; }

	protected override void OnStart()
	{
		// My own bike: start from what I picked last time.
		if ( !IsProxy && LastPicked is { } last )
		{
			Female = last.Female;
			Face = last.Face;
			Skin = last.Skin;
			Outfit = last.Outfit;
			Vehicle = last.Vehicle;
			Paint = last.Paint;
			Helmet = last.Helmet;
		}
	}

	protected override void OnUpdate()
	{
		if ( !IsProxy ) LastPicked = Look;
	}
}

/// <summary>
/// A rider's look: man or woman, face, skin tone, clothes and colours, and what they ride.
/// Also holds the lists of faces, tones, clothing and colours to pick from.
/// </summary>
public readonly record struct RiderLook( bool Female, int Face, int Skin, string Outfit, VehicleKind Vehicle, int Paint = 0, int Helmet = 0 )
{
	/// <summary>
	/// Motorcycle helmets (the user's own models). The first entry is "none".
	/// Offset is where the helmet's bottom-centre sits relative to the head bone (forward, left, up),
	/// and Scale sizes it to the head: measured so the top sits just above the crown
	/// (the human head runs from about 60 to 69 inches up, ~9 front-to-back, ~7.7 wide).
	/// </summary>
	public static readonly (string Name, string Model, Vector3 Offset, float Scale)[] Helmets =
	{
		("None", null, default, 1f),
		("Classic", "models/helmets/helmet_classic.vmdl", new Vector3( 0.85f, 0f, -1.8f ), 1.12f),
		("Sport", "models/helmets/helmet_sport.vmdl", new Vector3( 0.85f, 0f, -1.9f ), 1.0f),
	};

	/// <summary>The helmet model to wear, or null for none.</summary>
	public string HelmetModel => Helmet > 0 && Helmet < Helmets.Length ? Helmets[Helmet].Model : null;
	public Vector3 HelmetOffset => Helmet > 0 && Helmet < Helmets.Length ? Helmets[Helmet].Offset : default;
	public float HelmetScale => Helmet > 0 && Helmet < Helmets.Length ? Helmets[Helmet].Scale : 1f;

	public const string HumanModel = "models/citizen_human/human.vmdl";

	/// <summary>Changes whenever anything about the person or their clothes changes.</summary>
	public string Key => $"{Female}|{Face}|{Skin}|{Outfit}|{Helmet}";

	// ------------------------------------------------------------------ body

	// Faces are choices of the model's "Head" body group: five men's, then two women's.
	private static readonly int[] MaleHeads = { 0, 1, 2, 3, 4 };
	private static readonly int[] FemaleHeads = { 5, 6 };

	// Skin tones are the model's material groups.
	private static readonly string[] MaleSkins = { "body_01", "body_02", "body_03", "body_04", "body_05", "body_06", "body_07" };
	private static readonly string[] FemaleSkins = { "female_skin_light", "female_skin_dark" };

	public static int FaceCount( bool female ) => (female ? FemaleHeads : MaleHeads).Length;
	public static int SkinCount( bool female ) => (female ? FemaleSkins : MaleSkins).Length;

	public int HeadChoice => (Female ? FemaleHeads : MaleHeads)[Math.Clamp( Face, 0, FaceCount( Female ) - 1 )];
	public string SkinGroup => (Female ? FemaleSkins : MaleSkins)[Math.Clamp( Skin, 0, SkinCount( Female ) - 1 )];

	/// <summary>Body groups for a man's or woman's body (chest, legs, hands, feet), from s&box's own presets.</summary>
	public static ulong? BodyMask( bool female ) => ResourceLibrary.GetAll<Clothing>()
		.Where( c => c.Type == Clothing.ClothingType.PlayerModel && c.ResourcePath.Contains( "/body/human" ) )
		.FirstOrDefault( c => (c.BodyTags?.Has( "female" ) == true) == female )?.BodyGroupMask;

	// ------------------------------------------------------------------ clothing

	private static Dictionary<string, Clothing> _byName;

	public static string NameOf( Clothing c ) => System.IO.Path.GetFileNameWithoutExtension( c.ResourcePath );

	private static Dictionary<string, Clothing> ByName => _byName ??= ResourceLibrary.GetAll<Clothing>()
		.Where( c => c.Type == Clothing.ClothingType.Clothing && !string.IsNullOrEmpty( c.HumanAltModel ) )
		.GroupBy( NameOf )
		.ToDictionary( g => g.Key, g => g.First() );

	public static Clothing Find( string name ) => name is not null && ByName.TryGetValue( name.Trim(), out var c ) ? c : null;

	/// <summary>Which garage slot a piece of clothing goes in (null = not offered).</summary>
	public static OutfitSlot? SlotOf( Clothing c )
	{
		if ( c is null ) return null;
		var cat = c.Category.ToString();
		if ( cat.StartsWith( "Hat" ) || cat is "Headwear" ) return OutfitSlot.Headwear;
		if ( cat.StartsWith( "Hair" ) ) return OutfitSlot.Hair;
		if ( cat.StartsWith( "FacialHair" ) ) return OutfitSlot.FacialHair;
		if ( cat is "Tops" or "TShirt" or "Shirt" or "Hoodie" or "Sweatshirt" or "Jacket" or "Coat" or "Cardigan"
			or "Knitwear" or "Gilet" or "Vest" or "Dress" or "Suit" or "Costume" or "Fullbody" or "Uniform" ) return OutfitSlot.Top;
		if ( cat is "Bottoms" or "Jeans" or "Trousers" or "Shorts" or "Skirt" ) return OutfitSlot.Bottoms;
		if ( cat is "Footwear" or "Boots" or "Shoes" or "Trainers" or "Heels" or "Slippers" or "Sandals" ) return OutfitSlot.Shoes;
		if ( cat is "Gloves" ) return OutfitSlot.Gloves;
		return null;
	}

	/// <summary>Whether a man (<paramref name="female"/> false) or a woman can pick this.</summary>
	public static bool Allowed( Clothing c, bool female )
	{
		var cat = c.Category.ToString();
		var name = NameOf( c );
		// Women only
		bool womens = cat is "Dress" or "Skirt" or "Heels" or "HairLong" or "HairUpdo"
			|| name.Contains( "crop_top" ) || name.Contains( "leotard" ) || name is "hair_bobcut" or "hair_longbrown";
		// Men only
		bool mens = cat.StartsWith( "FacialHair" ) || cat is "HairShort" || name is "hair.loose.grey" or "hair_slicked_back_balding";
		return female ? !mens : !womens;
	}

	/// <summary>What you can pick for a slot. The first entry is null ("none").</summary>
	public static List<Clothing> Choices( OutfitSlot slot, bool female )
	{
		var list = new List<Clothing> { null };
		list.AddRange( ByName.Values.Where( c => SlotOf( c ) == slot && Allowed( c, female ) ).OrderBy( c => c.Title ) );
		return list;
	}

	public static List<(Clothing Item, int Colour)> ParseEntries( string outfit ) => (outfit ?? "")
		.Split( ';', StringSplitOptions.RemoveEmptyEntries )
		.Select( entry =>
		{
			var parts = entry.Split( '#' );
			int colour = parts.Length > 1 && int.TryParse( parts[1], out var n ) ? n : 0;
			return (Item: Find( parts[0] ), Colour: colour);
		} )
		.Where( e => e.Item is not null )
		.ToList();

	public static string Join( IEnumerable<(Clothing Item, int Colour)> items ) =>
		string.Join( ";", items.Where( e => e.Item is not null ).Select( e => e.Colour > 0 ? $"{NameOf( e.Item )}#{e.Colour}" : NameOf( e.Item ) ) );

	public static string Join( params string[] names ) => string.Join( ";", names.Where( n => Find( n ) is not null ) );

	// ------------------------------------------------------------------ colours

	/// <summary>Colours for clothes that don't have their own colour range. The first keeps the original look.</summary>
	public static readonly (string Name, Color? Color)[] ClothingColours =
	{
		("Original", null),
		("Red", new Color( 0.85f, 0.15f, 0.15f )),
		("Orange", new Color( 1f, 0.5f, 0.15f )),
		("Yellow", new Color( 1f, 0.85f, 0.2f )),
		("Green", new Color( 0.25f, 0.7f, 0.3f )),
		("Blue", new Color( 0.25f, 0.45f, 1f )),
		("Purple", new Color( 0.6f, 0.3f, 0.9f )),
		("Pink", new Color( 1f, 0.5f, 0.75f )),
		("Grey", new Color( 0.55f, 0.55f, 0.58f )),
		("Dark", new Color( 0.3f, 0.3f, 0.32f )),
	};

	/// <summary>Hair and beards have their own colour range (blonde → brown → black); these are the stops we offer.</summary>
	private static readonly (string Name, float At)[] HairShades =
	{
		("Natural", -1f), ("Platinum", 0f), ("Blonde", 0.15f), ("Ginger", 0.3f), ("Light brown", 0.45f),
		("Brown", 0.6f), ("Dark brown", 0.75f), ("Black", 0.9f), ("Grey", 1f),
	};

	public static int ColourCount( Clothing c ) => c.AllowTintSelect ? HairShades.Length : ClothingColours.Length;

	public static string ColourName( Clothing c, int colour )
	{
		if ( c is null ) return "-";
		if ( c.AllowTintSelect ) return HairShades[Math.Clamp( colour, 0, HairShades.Length - 1 )].Name;
		return ClothingColours[Math.Clamp( colour, 0, ClothingColours.Length - 1 )].Name;
	}

	/// <summary>The tint to draw this piece with, or null to leave it as it is.</summary>
	public static Color? TintFor( Clothing c, int colour )
	{
		if ( c.AllowTintSelect )
		{
			var shade = HairShades[Math.Clamp( colour, 0, HairShades.Length - 1 )];
			return c.TintSelection.Evaluate( shade.At < 0f ? c.TintDefault : shade.At );
		}
		return ClothingColours[Math.Clamp( colour, 0, ClothingColours.Length - 1 )].Color;
	}

	/// <summary>Bike paint choices. The first one (no colour) keeps the bike's own colours.</summary>
	public static readonly (string Name, Color? Color)[] Paints =
	{
		("Original", null),
		("Red", new Color( 0.9f, 0.12f, 0.12f )),
		("Orange", new Color( 1f, 0.45f, 0.08f )),
		("Yellow", new Color( 1f, 0.85f, 0.1f )),
		("Green", new Color( 0.2f, 0.8f, 0.25f )),
		("Teal", new Color( 0.1f, 0.8f, 0.8f )),
		("Blue", new Color( 0.15f, 0.4f, 1f )),
		("Purple", new Color( 0.6f, 0.25f, 0.95f )),
		("Pink", new Color( 1f, 0.4f, 0.75f )),
		("White", new Color( 0.95f, 0.95f, 0.95f )),
		("Black", new Color( 0.12f, 0.12f, 0.13f )),
	};

	public static string VehicleName( VehicleKind kind ) => kind switch
	{
		VehicleKind.MotorbikeA => "Motorbike A",
		VehicleKind.StreetBike => "Street Bike",
		VehicleKind.GoKart => "Go-Kart",
		VehicleKind.Atv => "4-Wheeler",
		_ => "Chopper",
	};

	/// <summary>The picked paint colour, or null for the bike's own colours.</summary>
	public Color? PaintColor => Paint > 0 && Paint < Paints.Length ? Paints[Paint].Color : null;

	// ------------------------------------------------------------------ lookup

	/// <summary>The look of the rider on this bike: their garage picks, or a fixed look for a computer rider.</summary>
	public static RiderLook For( GameObject bike )
	{
		if ( bike.Components.Get<RiderLoadout>( true ) is { } loadout ) return loadout.Look;
		var name = bike.Components.Get<RiderIdentity>( true )?.DisplayName ?? bike.Name;
		return ForComputer( name );
	}

	/// <summary>A fixed look for a computer rider, worked out from their name (the same on every PC).</summary>
	public static RiderLook ForComputer( string name )
	{
		uint h = 2166136261;
		foreach ( char ch in name ?? "" ) h = (h ^ ch) * 16777619;
		int Pick( int count, int salt ) => count <= 0 ? 0 : (int)((h / (uint)(1 + salt * 7)) % (uint)count);

		bool female = Pick( 2, 1 ) == 1;
		var helmets = new[] { "racer_helmet", "skater_helmet", "skater_helmet_camo", "skater_helmet_white", "tactical_helmet", "hard_hat" };
		var tops = new[] { "biker_jacket", "black_leather_jacket", "brown_leather_jacket", "bomber_jacket", "puffer_jacket_orange", "hoodie_black", "flannel_shirt" };
		var bottoms = new[] { "jeans", "jeans_black", "loose_jeans", "cargo_pants_army", "brown_cargo_pants", "trackie_bottoms_black" };
		var shoes = new[] { "black_boots", "army_boots", "trainers", "sneakers" };
		var outfit = Join( helmets[Pick( helmets.Length, 2 )], tops[Pick( tops.Length, 3 )], bottoms[Pick( bottoms.Length, 4 )], shoes[Pick( shoes.Length, 5 )], Pick( 3, 6 ) == 0 ? "fingerless_gloves" : "" );
		// Half the computer riders wear the classic bike helmet.
		return new RiderLook( female, Pick( FaceCount( female ), 7 ), Pick( SkinCount( female ), 8 ), outfit, VehicleKind.MotorbikeA, 0, Pick( 2, 9 ) );
	}
}
