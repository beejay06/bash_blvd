namespace BashBlvd.Race;

/// <summary>Which machine a rider is on. All of them ride the same; only the look differs.</summary>
public enum VehicleKind
{
	/// <summary>Facepunch's "Motorbike A" model (from the Rust collection on sbox.game).</summary>
	MotorbikeA,
	/// <summary>Our own chopper built from shapes, painted in the rider's colour.</summary>
	Chopper,
}

/// <summary>The groups of clothing you pick from on the garage screen.</summary>
public enum OutfitSlot
{
	Headwear,
	Hair,
	FacialHair,
	Top,
	Bottoms,
	Shoes,
	Gloves,
}

/// <summary>
/// What a human rider picked on the garage screen before the race: the person, their clothes and
/// their vehicle, plus whether they've pressed Ready. Lives on each player's bike and is set by that
/// player's game, so everyone sees everyone's picks.
///
/// People and clothes are s&box's own realistic humans (models/citizen_human) and the clothing made
/// for them. Computer riders don't have this component; they get a fixed look from their name
/// (see <see cref="RiderLook.ForComputer"/>).
/// </summary>
[Title( "Rider Loadout" ), Category( "Bash Blvd/Race" ), Icon( "checkroom" )]
public sealed class RiderLoadout : Component
{
	/// <summary>The person: file name of one of the human body presets (human01 … human11).</summary>
	[Sync] public string Person { get; set; } = "human01";

	/// <summary>Clothing file names, separated by ';'.</summary>
	[Sync] public string Outfit { get; set; } = "";

	[Sync] public VehicleKind Vehicle { get; set; } = VehicleKind.MotorbikeA;

	/// <summary>Bike paint: an index into <see cref="RiderLook.Paints"/> (0 = the bike's own colours).</summary>
	[Sync] public int Paint { get; set; }

	/// <summary>Pressed Ready on the garage screen.</summary>
	[Sync] public bool Ready { get; set; }

	public RiderLook Look => new( Person, Outfit, Vehicle, Paint );

	public Clothing Get( OutfitSlot slot ) => RiderLook.Parse( Outfit ).FirstOrDefault( c => RiderLook.SlotOf( c ) == slot );

	/// <summary>Wear <paramref name="item"/> in <paramref name="slot"/> (null = nothing there).</summary>
	public void Set( OutfitSlot slot, Clothing item )
	{
		var items = RiderLook.Parse( Outfit ).Where( c => RiderLook.SlotOf( c ) != slot ).ToList();
		if ( item is not null ) items.Add( item );
		Outfit = RiderLook.Join( items );
	}

	/// <summary>Step <paramref name="slot"/> to the next/previous choice.</summary>
	public void Cycle( OutfitSlot slot, int step )
	{
		var choices = RiderLook.Choices( slot );
		int i = choices.IndexOf( Get( slot ) );
		i = ((i + step) % choices.Count + choices.Count) % choices.Count;
		Set( slot, choices[i] );
	}

	public void CyclePerson( int step )
	{
		var people = RiderLook.People;
		if ( people.Count == 0 ) return;
		int i = people.FindIndex( p => RiderLook.NameOf( p ) == Person );
		i = ((i + step) % people.Count + people.Count) % people.Count;
		Person = RiderLook.NameOf( people[i] );
	}

	public void CyclePaint( int step )
	{
		int n = RiderLook.Paints.Length;
		Paint = ((Paint + step) % n + n) % n;
	}

	public void CycleVehicle( int step )
	{
		int n = Enum.GetValues<VehicleKind>().Length;
		Vehicle = (VehicleKind)((((int)Vehicle + step) % n + n) % n);
	}

	/// <summary>Your last picks, so the garage screen starts where you left off (until the game is closed).</summary>
	public static RiderLook? LastPicked { get; set; }

	protected override void OnStart()
	{
		// My own bike: start from what I picked last time.
		if ( !IsProxy && LastPicked is { } last )
		{
			Person = last.Person;
			Outfit = last.Outfit;
			Vehicle = last.Vehicle;
			Paint = last.Paint;
		}
	}

	protected override void OnUpdate()
	{
		if ( !IsProxy ) LastPicked = Look;
	}
}

/// <summary>
/// A rider's look: which person, what they're wearing and what they ride.
/// Also holds the lists of people and clothing to pick from.
/// </summary>
public readonly record struct RiderLook( string Person, string Outfit, VehicleKind Vehicle, int Paint = 0 )
{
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

	/// <summary>The picked paint colour, or null for the bike's own colours.</summary>
	public Color? PaintColor => Paint > 0 && Paint < Paints.Length ? Paints[Paint].Color : null;

	public const string HumanModel = "models/citizen_human/human.vmdl";

	/// <summary>Changes whenever anything visible changes.</summary>
	public string Key => $"{Person}|{Outfit}";

	// ------------------------------------------------------------------ catalogue

	private static List<Clothing> _people;
	private static Dictionary<string, Clothing> _byName;
	private static Dictionary<OutfitSlot, List<Clothing>> _choices;

	/// <summary>The realistic human bodies that ship with s&box: men first, then women.</summary>
	public static List<Clothing> People
	{
		get
		{
			_people ??= ResourceLibrary.GetAll<Clothing>()
				.Where( c => c.Type == Clothing.ClothingType.PlayerModel && c.ResourcePath.Contains( "/body/human" ) )
				.OrderBy( c => IsFemale( c ) ? 1 : 0 )
				.ThenBy( c => c.ResourcePath )
				.ToList();
			return _people;
		}
	}

	public static Clothing PersonByName( string name ) => People.FirstOrDefault( p => NameOf( p ) == name ) ?? People.FirstOrDefault();

	public static bool IsFemale( Clothing person ) => person?.BodyTags?.Has( "female" ) == true;

	/// <summary>"Man 3", "Woman 2" … for the garage screen.</summary>
	public static string PersonLabel( Clothing person )
	{
		if ( person is null ) return "?";
		bool female = IsFemale( person );
		int n = People.Where( p => IsFemale( p ) == female ).ToList().IndexOf( person ) + 1;
		return $"{(female ? "Woman" : "Man")} {n}";
	}

	public static string NameOf( Clothing c ) => System.IO.Path.GetFileNameWithoutExtension( c.ResourcePath );

	private static Dictionary<string, Clothing> ByName => _byName ??= ResourceLibrary.GetAll<Clothing>()
		.Where( c => c.Type == Clothing.ClothingType.Clothing && !string.IsNullOrEmpty( c.HumanAltModel ) )
		.GroupBy( NameOf )
		.ToDictionary( g => g.Key, g => g.First() );

	public static Clothing Find( string name ) => name is not null && ByName.TryGetValue( name.Trim(), out var c ) ? c : null;

	/// <summary>Which garage slot a piece of clothing goes in (null = not offered).</summary>
	public static OutfitSlot? SlotOf( Clothing c )
	{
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

	/// <summary>What you can pick for a slot. The first entry is null ("none").</summary>
	public static List<Clothing> Choices( OutfitSlot slot )
	{
		_choices ??= Enum.GetValues<OutfitSlot>().ToDictionary( s => s, s =>
		{
			var list = new List<Clothing> { null };
			list.AddRange( ByName.Values.Where( c => SlotOf( c ) == s ).OrderBy( c => c.Title ) );
			return list;
		} );
		return _choices[slot];
	}

	public static List<Clothing> Parse( string outfit ) => (outfit ?? "")
		.Split( ';', StringSplitOptions.RemoveEmptyEntries )
		.Select( Find )
		.Where( c => c is not null )
		.ToList();

	public static string Join( IEnumerable<Clothing> items ) => string.Join( ";", items.Where( c => c is not null ).Select( NameOf ) );

	public static string Join( params string[] names ) => string.Join( ";", names.Where( n => Find( n ) is not null ) );

	/// <summary>The look of the rider on this bike: their garage picks, or a fixed look for a computer rider.</summary>
	public static RiderLook For( GameObject bike )
	{
		if ( bike.Components.Get<RiderLoadout>( true ) is { } loadout ) return loadout.Look;
		var name = bike.Components.Get<RiderIdentity>( true )?.DisplayName ?? bike.Name;
		return ForComputer( name );
	}

	// ------------------------------------------------------------------ computer riders

	/// <summary>A fixed look for a computer rider, worked out from their name (the same on every PC).</summary>
	public static RiderLook ForComputer( string name )
	{
		uint h = 2166136261;
		foreach ( char ch in name ?? "" ) h = (h ^ ch) * 16777619;
		int Pick( int count, int salt ) => count <= 0 ? 0 : (int)((h / (uint)(1 + salt * 7)) % (uint)count);

		var people = People;
		var person = people.Count > 0 ? NameOf( people[Pick( people.Count, 1 )] ) : "human01";
		var helmets = new[] { "racer_helmet", "skater_helmet", "skater_helmet_camo", "skater_helmet_white", "tactical_helmet", "hard_hat" };
		var tops = new[] { "biker_jacket", "black_leather_jacket", "brown_leather_jacket", "bomber_jacket", "puffer_jacket_orange", "hoodie_black", "flannel_shirt" };
		var bottoms = new[] { "jeans", "jeans_black", "loose_jeans", "cargo_pants_army", "brown_cargo_pants", "trackie_bottoms_black" };
		var shoes = new[] { "black_boots", "army_boots", "trainers", "sneakers" };
		var outfit = Join( helmets[Pick( helmets.Length, 2 )], tops[Pick( tops.Length, 3 )], bottoms[Pick( bottoms.Length, 4 )], shoes[Pick( shoes.Length, 5 )], Pick( 3, 6 ) == 0 ? "fingerless_gloves" : "" );
		return new RiderLook( person, outfit, VehicleKind.MotorbikeA );
	}
}
