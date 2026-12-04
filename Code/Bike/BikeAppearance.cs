using BashBlvd.Race;

namespace BashBlvd.Bike;

/// <summary>
/// What the bike looks like, picked on the garage screen (see <see cref="RiderLoadout"/>):
/// <list type="bullet">
/// <item>Motorbike A: Facepunch's model from the Rust collection, with its wheels spinning and bars turning.</item>
/// <item>Chopper: our own bike built from engine shapes, painted in the rider's colour
/// (parts named "Frame" and "Tank" get it from <see cref="RiderIdentity"/>).</item>
/// </list>
/// Built at runtime under the bike's Visual object, and rebuilt when the pick changes.
/// </summary>
[Title( "Bike Appearance" ), Category( "Bash Blvd/Bike" ), Icon( "two_wheeler" )]
public sealed class BikeAppearance : Component
{
	// Note: the fit values for each vehicle (seat, lean, grips, wheels, paint parts) are plain code values,
	// not editor [Property] settings, so they always come from the code. As editor settings they were frozen
	// at their first values in the player prefab's in-memory copy and code reloads never updated them.

	[RequireComponent] public BikeController Bike { get; set; }

	[Property] public Color PaintColor { get; set; } = new Color( 0.95f, 0.15f, 0.2f );
	[Property] public float WheelRadius { get; set; } = 14f;

	/// <summary>Facepunch's Motorbike A. Cloud.Model bundles it with the game, so every player has it.</summary>
	private static Model MotorbikeAModel => Cloud.Model( "rust.motorbikea" );

	/// <summary>Motorbike A: how far the rider sits from where they sit on the chopper (forward, left, up).</summary>
	public Vector3 MotorbikeSeat { get; set; } = new( 6f, 0f, -4f );
	/// <summary>Motorbike A: how far the handlebars turn at full steer, in degrees.</summary>
	public float MotorbikeBarTurn { get; set; } = 18f;
	public float MotorbikeWheelRadius { get; set; } = 14f;
	/// <summary>Motorbike A: where the hands hold the bars, left grip (forward, left, up). The right grip mirrors it.</summary>
	public Vector3 MotorbikeGrip { get; set; } = new( 5f, 13f, 50f );
	/// <summary>Motorbike A: which of its materials take the paint colour (names contain this).</summary>
	public List<string> MotorbikePaintMaterials { get; set; } = new() { "motorbike_2" };

	/// <summary>Chopper: where the hands hold the bars, left grip. The right grip mirrors it.</summary>
	public Vector3 ChopperGrip { get; set; } = new( -2f, 10f, 51f );

	/// <summary>Motorbike A: how far the rider leans forward toward the bars, in degrees.</summary>
	public float MotorbikeLean { get; set; } = 12f;

	// --- Street Bike: the user's own motorcycle (models/bike_standard), body plus two separate wheels ---
	public const string StreetBodyModel = "models/bike_standard/body.vmdl";
	public const string StreetWheelFrontModel = "models/bike_standard/wheel_front.vmdl";
	public const string StreetWheelRearModel = "models/bike_standard/wheel_rear.vmdl";
	/// <summary>Street Bike: where the rider sits, relative to the chopper seat (forward, left, up).</summary>
	public Vector3 StreetSeat { get; set; } = new( 11f, 0f, -9f );
	public float StreetLean { get; set; } = 45f;
	/// <summary>Street Bike: left grip (forward, left, up); the right grip mirrors it.</summary>
	public Vector3 StreetGrip { get; set; } = new( 14.3f, 11.3f, 34.2f );   // middle of the rubber grip (measured from the model)
	public Vector3 StreetFrontHub { get; set; } = new( 27.76f, 0f, 12.4f );
	public Vector3 StreetRearHub { get; set; } = new( -26.18f, 0f, 12.4f );
	public float StreetWheelRadius { get; set; } = 13f;
	/// <summary>Street Bike: which of its materials take the paint colour (names contain this).</summary>
	public List<string> StreetPaintMaterials { get; set; } = new() { "_red_" };

	// --- Go-Kart: the user's two-seat kart (models/vehicles/go_kart): body, four wheels, steering wheel ---
	private const string KartFolder = "models/vehicles/go_kart/";
	/// <summary>Go-Kart: where the driver sits, relative to the chopper seat (forward, left, up).</summary>
	public Vector3 KartSeat { get; set; } = new( 5f, 7f, -39f );
	/// <summary>Go-Kart: how far the driver leans forward toward the wheel (the seated pose itself leans back).</summary>
	public float KartLean { get; set; } = 30f;
	/// <summary>Go-Kart: middle of the steering wheel (forward, left, up).</summary>
	public Vector3 KartSteeringCentre { get; set; } = new( 14.3f, 6.92f, 25.13f );
	/// <summary>Go-Kart: hands hold the wheel this far either side of its middle.</summary>
	public float KartGripSpread { get; set; } = 6f;
	/// <summary>Go-Kart: how far the steering wheel turns at full steer, in degrees.</summary>
	public float KartWheelTurn { get; set; } = 90f;
	/// <summary>Go-Kart: how far the front wheels turn at full steer, in degrees.</summary>
	public float KartFrontTurn { get; set; } = 22f;
	/// <summary>Go-Kart: where the feet rest on the pedals, left foot (forward, left, up); the right mirrors it about the seat.</summary>
	public Vector3 KartFoot { get; set; } = new( 23f, 10f, 13f );
	public float KartWheelRadius { get; set; } = 7.6f;
	public List<string> KartPaintMaterials { get; set; } = new() { "red_main", "metal_red", "paint" };

	// --- 4-Wheeler: the user's ATV (models/vehicles/atv): body plus four wheels ---
	private const string AtvFolder = "models/vehicles/atv/";
	public Vector3 AtvSeat { get; set; } = new( 4f, 0f, -12f );
	public float AtvLean { get; set; } = 40f;
	/// <summary>4-Wheeler: left grip on the handlebar (forward, left, up); the right mirrors it.</summary>
	public Vector3 AtvGrip { get; set; } = new( 7f, 12f, 36.5f );
	public float AtvWheelRadius { get; set; } = 11.5f;
	public float AtvFrontTurn { get; set; } = 25f;
	public List<string> AtvPaintMaterials { get; set; } = new() { "summer_travel_003" };

	// Steering column direction (from the wheel toward the driver, up and back).
	private static readonly Vector3 KartColumn = new Vector3( -0.75f, 0f, 0.66f ).Normal;

	/// <summary>How far the rider leans forward on <paramref name="kind"/>, in degrees.</summary>
	public float SeatLean( VehicleKind kind ) => kind switch
	{
		VehicleKind.GoKart => KartLean,
		VehicleKind.Atv => AtvLean,
		VehicleKind.MotorbikeA => MotorbikeLean,
		VehicleKind.StreetBike => StreetLean,
		_ => 0f,
	};

	/// <summary>Where the rider sits on <paramref name="kind"/>, relative to the chopper seat.</summary>
	public Vector3 SeatAdjust( VehicleKind kind ) => kind switch
	{
		VehicleKind.GoKart => KartSeat,
		VehicleKind.Atv => AtvSeat,
		VehicleKind.MotorbikeA => MotorbikeSeat,
		VehicleKind.StreetBike => StreetSeat,
		_ => Vector3.Zero,
	};

	private static readonly Color Black = new( 0.05f, 0.05f, 0.06f );
	private static readonly Color DarkGrey = new( 0.18f, 0.18f, 0.2f );
	private static readonly Color Chrome = new( 0.78f, 0.8f, 0.85f );
	private static readonly Color Lamp = new( 1f, 0.95f, 0.75f );

	private GameObject _root;
	private VehicleKind _builtKind;
	private int _builtPaint = -1;
	private GameObject _wheelFront, _wheelRear;
	// Go-Kart: its four wheels (front ones steer) and the steering wheel.
	private readonly List<(GameObject Wheel, bool Front)> _kartWheels = new();
	private GameObject _kartSteering;
	private ModelRenderer _kart;
	private ModelRenderer _atv;
	private float _wheelAngle;

	// Street Bike: the body (paint goes on it).
	private ModelRenderer _street;

	// Motorbike A: the model and the rest pose of the bones we move (model space).
	private SkinnedModelRenderer _moto;
	private BoneCollection.Bone _boneWheelF, _boneWheelR, _boneColumn, _boneFork;
	private Transform _restWheelF, _restWheelR, _restColumn, _restFork;

	protected override void OnAwake() => Build();

	/// <summary>Build the bike's look. Safe to call again: it rebuilds if a code reload threw the built parts away.</summary>
	private void Build()
	{
		var visual = Bike.Visual;
		if ( !visual.IsValid() || _root.IsValid() ) return;
		foreach ( var old in visual.Children.Where( c => c.Name == "Bike Model" ).ToList() ) old.Destroy();

		// Hide the old box parts (not the rider).
		foreach ( var child in visual.Children )
		{
			if ( child == Bike.Rider ) continue;
			foreach ( var r in child.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) ) r.Enabled = false;
		}

		var root = new GameObject( visual, true, "Bike Model" );
		root.Flags |= GameObjectFlags.NotSaved;
		_root = root;
		_moto = null;
		_street = null;
		_wheelFront = _wheelRear = null;
		_kartWheels.Clear();
		_kartSteering = null;
		_kart = null;
		_atv = null;
		var look = RiderLook.For( GameObject );
		_builtKind = look.Vehicle;
		_builtPaint = look.Paint;
		var paintColor = look.PaintColor ?? BasePaint;

		if ( _builtKind == VehicleKind.StreetBike && BuildStreetBike( root ) ) return;
		if ( _builtKind == VehicleKind.GoKart && BuildKart( root ) ) return;
		if ( _builtKind == VehicleKind.Atv && BuildAtv( root ) ) return;
		if ( _builtKind is VehicleKind.MotorbikeA or VehicleKind.StreetBike )
		{
			BuildMotorbikeA( root );   // also the fallback if the Street Bike's files are missing
			return;
		}

		var box = Model.Load( "models/dev/box.vmdl" );
		var ball = Model.Load( "models/dev/sphere.vmdl" );
		var wheel = Model.Load( "models/citizen_props/wheel01.vmdl" );
		var mat = Material.Load( "materials/default.vmat" );

		GameObject Part( string name, Model model, float modelSize, Vector3 pos, Vector3 size, Color tint, Rotation rot = default, bool keepMaterial = false )
		{
			var go = new GameObject( root, true, name );
			go.LocalPosition = pos;
			go.LocalRotation = rot == default ? Rotation.Identity : rot;
			go.LocalScale = size / modelSize;
			var mr = go.Components.Create<ModelRenderer>();
			mr.Model = model;
			if ( !keepMaterial ) mr.MaterialOverride = mat;
			mr.Tint = tint;
			return go;
		}

		// A box stretched between two points, like a tube.
		GameObject Tube( string name, Vector3 a, Vector3 b, float thickness, Color tint )
		{
			var dir = b - a;
			return Part( name, box, 50f, (a + b) * 0.5f, new Vector3( dir.Length, thickness, thickness ), tint, Rotation.LookAt( dir.Normal ) );
		}

		float d = WheelRadius * 2f;
		_wheelFront = Part( "Wheel Front", wheel, 42.3f, new Vector3( 30, 0, WheelRadius ), new Vector3( d, 9f / 14.4f * 42.3f, d ), Color.White, keepMaterial: true );
		_wheelRear = Part( "Wheel Rear", wheel, 42.3f, new Vector3( -30, 0, WheelRadius ), new Vector3( d, 11f / 14.4f * 42.3f, d ), Color.White, keepMaterial: true );

		// Frame (paint colour)
		Tube( "Frame", new Vector3( -28, 0, 16 ), new Vector3( 20, 0, 42 ), 6, paintColor );
		Tube( "Frame", new Vector3( -24, 0, 36 ), new Vector3( 16, 0, 40 ), 5, paintColor );
		Tube( "Frame", new Vector3( 18, 0, 42 ), new Vector3( 4, 0, 14 ), 5, paintColor );

		// Engine, tank, seat, tail
		Part( "Engine", box, 50f, new Vector3( 0, 0, 22 ), new Vector3( 22, 13, 16 ), DarkGrey );
		Part( "Cylinder", box, 50f, new Vector3( 6, 0, 31 ), new Vector3( 10, 11, 10 ), Chrome, Rotation.FromPitch( -15 ) );
		Part( "Tank", ball, 64f, new Vector3( 7, 0, 41 ), new Vector3( 26, 17, 13 ), paintColor );
		Part( "Seat", box, 50f, new Vector3( -12, 0, 39 ), new Vector3( 26, 12, 5 ), Black );
		Part( "Tank", box, 50f, new Vector3( -30, 0, 38 ), new Vector3( 16, 10, 4 ), paintColor, Rotation.FromPitch( 10 ) );

		// Front end: fork legs, bars, grips, headlight, fender
		Tube( "Fork", new Vector3( 30, 6, 14 ), new Vector3( 22, 6, 46 ), 3, Chrome );
		Tube( "Fork", new Vector3( 30, -6, 14 ), new Vector3( 22, -6, 46 ), 3, Chrome );
		// Tall "ape hanger" bars that come back to meet the rider's hands
		Tube( "Handlebar", new Vector3( 22, 7, 46 ), new Vector3( 1, 10, 52 ), 2.5f, Chrome );
		Tube( "Handlebar", new Vector3( 22, -7, 46 ), new Vector3( 1, -10, 52 ), 2.5f, Chrome );
		Part( "Grip", box, 50f, new Vector3( -2, 10, 51 ), new Vector3( 6, 5, 4 ), Black );
		Part( "Grip", box, 50f, new Vector3( -2, -10, 51 ), new Vector3( 6, 5, 4 ), Black );
		Part( "Headlight", ball, 64f, new Vector3( 27, 0, 42 ), new Vector3( 8, 10, 10 ), Lamp );
		Part( "Tank", box, 50f, new Vector3( 31, 0, 30 ), new Vector3( 18, 8, 2 ), paintColor, Rotation.FromPitch( -10 ) );

		// Exhaust and foot pegs
		Tube( "Exhaust", new Vector3( 4, -9, 14 ), new Vector3( -30, -9, 24 ), 5, Chrome );
		Part( "Peg", box, 50f, new Vector3( -4, 11, 19 ), new Vector3( 5, 7, 2 ), Black );
		Part( "Peg", box, 50f, new Vector3( -4, -11, 19 ), new Vector3( 5, 7, 2 ), Black );
	}

	private void BuildMotorbikeA( GameObject root )
	{
		var go = new GameObject( root, true, "Motorbike A" );
		go.Flags |= GameObjectFlags.NotSaved;
		_moto = go.Components.Create<SkinnedModelRenderer>();
		_moto.Model = MotorbikeAModel;

		var bones = _moto.Model.Bones.AllBones.ToList();
		BoneCollection.Bone Find( string name ) => bones.FirstOrDefault( b => b.Name == name );
		_boneWheelF = Find( "Wheel_Front" );
		_boneWheelR = Find( "Wheel_Rear" );
		_boneColumn = Find( "SteeringColumn" );
		_boneFork = Find( "FrontSuspension" );
		Transform Rest( BoneCollection.Bone b ) => b?.LocalTransform ?? default;
		_restWheelF = Rest( _boneWheelF );
		_restWheelR = Rest( _boneWheelR );
		_restColumn = Rest( _boneColumn );
		_restFork = Rest( _boneFork );
		PaintMotorbike( RiderLook.For( GameObject ).PaintColor );
	}

	/// <summary>The user's motorcycle: body, plus the two wheels as their own objects so they can spin.</summary>
	private bool BuildStreetBike( GameObject root )
	{
		var body = Model.Load( StreetBodyModel );
		if ( body is null || body.IsError ) return false;

		var go = new GameObject( root, true, "Street Bike" );
		go.Flags |= GameObjectFlags.NotSaved;
		_street = go.Components.Create<ModelRenderer>();
		_street.Model = body;

		GameObject Wheel( string name, string model, Vector3 hub )
		{
			var w = new GameObject( root, true, name );
			w.Flags |= GameObjectFlags.NotSaved;
			w.LocalPosition = hub;
			w.Components.Create<ModelRenderer>().Model = Model.Load( model );
			return w;
		}
		_wheelFront = Wheel( "Wheel Front", StreetWheelFrontModel, StreetFrontHub );
		_wheelRear = Wheel( "Wheel Rear", StreetWheelRearModel, StreetRearHub );
		PaintMotorbike( RiderLook.For( GameObject ).PaintColor );
		return true;
	}

	/// <summary>The user's go-kart: body, four wheels (front ones steer) and a steering wheel that turns.</summary>
	private bool BuildKart( GameObject root )
	{
		var body = Model.Load( KartFolder + "body.vmdl" );
		if ( body is null || body.IsError ) return false;
		var go = new GameObject( root, true, "Go-Kart" );
		go.Flags |= GameObjectFlags.NotSaved;
		_kart = go.Components.Create<ModelRenderer>();
		_kart.Model = body;

		GameObject Piece( string name, Vector3 at )
		{
			var p = new GameObject( root, true, name );
			p.Flags |= GameObjectFlags.NotSaved;
			p.LocalPosition = at;
			p.Components.Create<ModelRenderer>().Model = Model.Load( KartFolder + name + ".vmdl" );
			return p;
		}
		// Hub positions from the split model (forward, left, up).
		_kartWheels.Add( (Piece( "wheel_fl", new Vector3( 26.31f, 22.01f, 7.58f ) ), true) );
		_kartWheels.Add( (Piece( "wheel_fr", new Vector3( 26.31f, -22.01f, 7.58f ) ), true) );
		_kartWheels.Add( (Piece( "wheel_rl", new Vector3( -27.96f, 20.91f, 7.58f ) ), false) );
		_kartWheels.Add( (Piece( "wheel_rr", new Vector3( -27.96f, -20.91f, 7.58f ) ), false) );
		_kartSteering = Piece( "steering", KartSteeringCentre );
		PaintMotorbike( RiderLook.For( GameObject ).PaintColor );
		return true;
	}

	/// <summary>The user's ATV: body plus four wheels (the front ones steer).</summary>
	private bool BuildAtv( GameObject root )
	{
		var body = Model.Load( AtvFolder + "body.vmdl" );
		if ( body is null || body.IsError ) return false;
		var go = new GameObject( root, true, "4-Wheeler" );
		go.Flags |= GameObjectFlags.NotSaved;
		_atv = go.Components.Create<ModelRenderer>();
		_atv.Model = body;
		void Wheel( string name, Vector3 at, bool front )
		{
			var w = new GameObject( root, true, name );
			w.Flags |= GameObjectFlags.NotSaved;
			w.LocalPosition = at;
			w.Components.Create<ModelRenderer>().Model = Model.Load( AtvFolder + name + ".vmdl" );
			_kartWheels.Add( (w, front) );
		}
		// Hub positions from the converted model (forward, left, up).
		Wheel( "wheel_fl", new Vector3( 22.95f, 15.6f, 11.52f ), true );
		Wheel( "wheel_fr", new Vector3( 22.84f, -15.6f, 11.52f ), true );
		Wheel( "wheel_rl", new Vector3( -22.88f, 15.64f, 11.51f ), false );
		Wheel( "wheel_rr", new Vector3( -22.91f, -15.64f, 11.54f ), false );
		PaintMotorbike( RiderLook.For( GameObject ).PaintColor );
		return true;
	}

	/// <summary>The kart's steering wheel turn right now.</summary>
	private Rotation KartWheelRotation => Rotation.FromAxis( KartColumn, -Bike.SteerAmount * KartWheelTurn );

	/// <summary>
	/// How a hand holds its grip, relative to the bike's Visual object: the grip point, the bar's direction
	/// (pointing out toward the bar end, where the pinky goes) and the way the fingers point before they wrap
	/// round it. side: +1 left, -1 right.
	/// </summary>
	public (Vector3 Point, Vector3 BarAxis, Vector3 HandDir)? GripFrame( int side )
	{
		if ( GripLocal( side ) is not Vector3 point ) return null;
		if ( _kart.IsValid() )
		{
			// Steering wheel at "quarter to three": the rim runs up and down at the hands; fingers wrap from outside in.
			var turn = KartWheelRotation;
			var lateral = new Vector3( 0f, side, 0f );
			var rim = Vector3.Cross( KartColumn, lateral ).Normal;   // along the rim at this side
			if ( rim.z < 0f ) rim = -rim;
			return (point, turn * rim, turn * (KartColumn * -0.5f - lateral * 0.85f).Normal);
		}
		// Handlebars: the bar runs out to the side; fingers point forward and down over the top of it.
		// (The Street Bike's bars sweep back and down a little toward the ends.)
		var bar = _street.IsValid() ? new Vector3( -0.27f, side, -0.3f ).Normal : new Vector3( 0f, side, 0f );
		var dir = new Vector3( 1f, 0f, -0.55f ).Normal;
		if ( _moto.IsValid() && _boneColumn is not null && _boneWheelF is not null )
		{
			var axis = (_restColumn.Position - _restWheelF.Position).Normal;
			var steer = Rotation.FromAxis( axis, Bike.SteerAmount * MotorbikeBarTurn );
			bar = steer * bar; dir = steer * dir;
		}
		return (point, bar, dir);
	}

	/// <summary>Where a foot rests, relative to the bike's Visual object (null = sit normally). side: +1 left, -1 right.</summary>
	public Vector3? FootLocal( int side )
	{
		if ( !_kart.IsValid() ) return null;
		var seatLeft = KartSeat.y;
		return new Vector3( KartFoot.x, seatLeft + (KartFoot.y - seatLeft) * side, KartFoot.z );
	}

	/// <summary>Which way punches and kicks reach on this vehicle: kart kicks go out flat at hip height.</summary>
	public bool LowSeat => _kart.IsValid();

	/// <summary>Colour the body panels of Motorbike A, the Street Bike or the Go-Kart (null = their own colours).</summary>
	private void PaintMotorbike( Color? paint )
	{
		ModelRenderer target = _moto.IsValid() ? _moto : _street.IsValid() ? _street : _kart.IsValid() ? _kart : _atv;
		var names = _moto.IsValid() ? MotorbikePaintMaterials : _street.IsValid() ? StreetPaintMaterials : _kart.IsValid() ? KartPaintMaterials : AtvPaintMaterials;
		if ( !target.IsValid() ) return;
		var mats = target.Materials;
		for ( int i = 0; i < mats.Count; i++ )
		{
			var original = mats.GetOriginal( i );
			bool body = original is not null && names.Any( n => original.Name.Contains( n, StringComparison.OrdinalIgnoreCase ) );
			if ( paint is not Color c || !body )
			{
				mats.SetOverride( i, null );
				continue;
			}
			var copy = original.CreateCopy();
			copy.Set( "g_vColorTint", c );
			mats.SetOverride( i, copy );
		}
		mats.Apply();
	}

	/// <summary>The rider's own colour, used when they keep the "Original" paint on the chopper.</summary>
	private Color BasePaint => Components.Get<RiderIdentity>( true )?.BikeColor ?? PaintColor;

	/// <summary>
	/// Where a hand holds the bars, relative to the bike's Visual object, turning with the steering.
	/// side: +1 left, -1 right.
	/// </summary>
	public Vector3? GripLocal( int side )
	{
		if ( !_root.IsValid() ) return null;
		if ( _street.IsValid() )
			return new Vector3( StreetGrip.x, StreetGrip.y * side, StreetGrip.z );
		if ( _atv.IsValid() )
			return new Vector3( AtvGrip.x, AtvGrip.y * side, AtvGrip.z );
		if ( _kart.IsValid() )
			return KartSteeringCentre + KartWheelRotation * new Vector3( 0f, KartGripSpread * side, 0f );
		if ( !_moto.IsValid() )
		{
			var g = ChopperGrip;
			return new Vector3( g.x, g.y * side, g.z );
		}
		var grip = new Vector3( MotorbikeGrip.x, MotorbikeGrip.y * side, MotorbikeGrip.z );
		if ( _boneColumn is null || _boneWheelF is null ) return grip;
		var pivot = _restColumn.Position;
		var axis = (_restColumn.Position - _restWheelF.Position).Normal;
		var steer = Rotation.FromAxis( axis, Bike.SteerAmount * MotorbikeBarTurn );
		return pivot + steer * (grip - pivot);
	}

	protected override void OnUpdate()
	{
		// Picked a different vehicle on the garage screen: build the new one.
		var want = RiderLook.For( GameObject );
		if ( _root.IsValid() && want.Vehicle != _builtKind )
		{
			_root.Destroy();
			_root = null;
		}
		else if ( _root.IsValid() && want.Paint != _builtPaint )
		{
			// New paint: Motorbike A just changes colour; the chopper is rebuilt in the new colour.
			_builtPaint = want.Paint;
			if ( _moto.IsValid() || _street.IsValid() || _kart.IsValid() || _atv.IsValid() ) PaintMotorbike( want.PaintColor );
			else { _root.Destroy(); _root = null; }
		}
		if ( !_root.IsValid() )
		{
			Build();
			if ( !_root.IsValid() ) return;
		}

		// Spin the wheels with road speed.
		float radius = _moto.IsValid() ? MotorbikeWheelRadius : _street.IsValid() ? StreetWheelRadius : _kart.IsValid() ? KartWheelRadius : _atv.IsValid() ? AtvWheelRadius : WheelRadius;
		_wheelAngle += Bike.ForwardSpeed / radius * Time.Delta * (180f / MathF.PI);
		_wheelAngle %= 360f;
		if ( _wheelFront.IsValid() )
		{
			var spin = Rotation.FromPitch( _wheelAngle );
			_wheelFront.LocalRotation = spin;
			_wheelRear.LocalRotation = spin;
		}
		if ( _kartWheels.Count > 0 )
		{
			var spin = Rotation.FromPitch( _wheelAngle );
			var turn = Rotation.FromYaw( Bike.SteerAmount * (_atv.IsValid() ? AtvFrontTurn : KartFrontTurn) );
			foreach ( var (wheel, front) in _kartWheels )
				if ( wheel.IsValid() ) wheel.LocalRotation = front ? turn * spin : spin;
			if ( _kartSteering.IsValid() ) _kartSteering.LocalRotation = KartWheelRotation;
		}
	}

	/// <summary>Motorbike A: turn the bars and spin the wheels, just before the frame is drawn.</summary>
	protected override void OnPreRender()
	{
		if ( !_moto.IsValid() || _boneWheelF is null || _boneWheelR is null ) return;

		var spin = Rotation.FromPitch( _wheelAngle );
		_moto.SetBoneTransform( _boneWheelR, new Transform( _restWheelR.Position, spin * _restWheelR.Rotation ) );

		// The front end turns about the steering head (along the fork's rake).
		var steer = Rotation.Identity;
		var pivot = _restColumn.Position;
		if ( _boneColumn is not null && _boneFork is not null )
		{
			var axis = (_restColumn.Position - _restWheelF.Position).Normal;
			steer = Rotation.FromAxis( axis, Bike.SteerAmount * MotorbikeBarTurn );
			_moto.SetBoneTransform( _boneColumn, new Transform( _restColumn.Position, steer * _restColumn.Rotation ) );
			_moto.SetBoneTransform( _boneFork, new Transform( pivot + steer * (_restFork.Position - pivot), steer * _restFork.Rotation ) );
		}
		_moto.SetBoneTransform( _boneWheelF, new Transform( pivot + steer * (_restWheelF.Position - pivot), steer * spin * _restWheelF.Rotation ) );
	}
}
