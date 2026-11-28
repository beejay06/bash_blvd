namespace BashBlvd.Bike;

/// <summary>
/// A nicer-looking placeholder bike built from engine shapes (real wheels, round tank and headlight,
/// angled tubes) in place of the plain boxes. Built when the game starts, under the bike's Visual object.
/// Parts named "Frame" and "Tank" get the rider's colour from <see cref="BashBlvd.Race.RiderIdentity"/>.
/// Swap this out for a proper bike model when there is one.
/// </summary>
[Title( "Bike Appearance" ), Category( "Bash Blvd/Bike" ), Icon( "two_wheeler" )]
public sealed class BikeAppearance : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	[Property] public Color PaintColor { get; set; } = new Color( 0.95f, 0.15f, 0.2f );
	[Property] public float WheelRadius { get; set; } = 14f;

	private static readonly Color Black = new( 0.05f, 0.05f, 0.06f );
	private static readonly Color DarkGrey = new( 0.18f, 0.18f, 0.2f );
	private static readonly Color Chrome = new( 0.78f, 0.8f, 0.85f );
	private static readonly Color Lamp = new( 1f, 0.95f, 0.75f );

	private GameObject _wheelFront, _wheelRear;
	private float _wheelAngle;

	protected override void OnAwake() => Build();

	/// <summary>Build the bike's look. Safe to call again: it rebuilds if a code reload threw the built parts away.</summary>
	private void Build()
	{
		var visual = Bike.Visual;
		if ( !visual.IsValid() || _wheelFront.IsValid() ) return;
		foreach ( var old in visual.Children.Where( c => c.Name == "Bike Model" ).ToList() ) old.Destroy();

		// Hide the old box parts (not the rider).
		foreach ( var child in visual.Children )
		{
			if ( child == Bike.Rider ) continue;
			foreach ( var r in child.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) ) r.Enabled = false;
		}

		var root = new GameObject( visual, true, "Bike Model" );
		root.Flags |= GameObjectFlags.NotSaved;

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
		Tube( "Frame", new Vector3( -28, 0, 16 ), new Vector3( 20, 0, 42 ), 6, PaintColor );
		Tube( "Frame", new Vector3( -24, 0, 36 ), new Vector3( 16, 0, 40 ), 5, PaintColor );
		Tube( "Frame", new Vector3( 18, 0, 42 ), new Vector3( 4, 0, 14 ), 5, PaintColor );

		// Engine, tank, seat, tail
		Part( "Engine", box, 50f, new Vector3( 0, 0, 22 ), new Vector3( 22, 13, 16 ), DarkGrey );
		Part( "Cylinder", box, 50f, new Vector3( 6, 0, 31 ), new Vector3( 10, 11, 10 ), Chrome, Rotation.FromPitch( -15 ) );
		Part( "Tank", ball, 64f, new Vector3( 7, 0, 41 ), new Vector3( 26, 17, 13 ), PaintColor );
		Part( "Seat", box, 50f, new Vector3( -12, 0, 39 ), new Vector3( 26, 12, 5 ), Black );
		Part( "Tank", box, 50f, new Vector3( -30, 0, 38 ), new Vector3( 16, 10, 4 ), PaintColor, Rotation.FromPitch( 10 ) );

		// Front end: fork legs, bars, grips, headlight, fender
		Tube( "Fork", new Vector3( 30, 6, 14 ), new Vector3( 22, 6, 46 ), 3, Chrome );
		Tube( "Fork", new Vector3( 30, -6, 14 ), new Vector3( 22, -6, 46 ), 3, Chrome );
		// Tall "ape hanger" bars that come back to meet the rider's hands
		Tube( "Handlebar", new Vector3( 22, 7, 46 ), new Vector3( 1, 10, 52 ), 2.5f, Chrome );
		Tube( "Handlebar", new Vector3( 22, -7, 46 ), new Vector3( 1, -10, 52 ), 2.5f, Chrome );
		Part( "Grip", box, 50f, new Vector3( -2, 10, 51 ), new Vector3( 6, 5, 4 ), Black );
		Part( "Grip", box, 50f, new Vector3( -2, -10, 51 ), new Vector3( 6, 5, 4 ), Black );
		Part( "Headlight", ball, 64f, new Vector3( 27, 0, 42 ), new Vector3( 8, 10, 10 ), Lamp );
		Part( "Tank", box, 50f, new Vector3( 31, 0, 30 ), new Vector3( 18, 8, 2 ), PaintColor, Rotation.FromPitch( -10 ) );

		// Exhaust and foot pegs
		Tube( "Exhaust", new Vector3( 4, -9, 14 ), new Vector3( -30, -9, 24 ), 5, Chrome );
		Part( "Peg", box, 50f, new Vector3( -4, 11, 19 ), new Vector3( 5, 7, 2 ), Black );
		Part( "Peg", box, 50f, new Vector3( -4, -11, 19 ), new Vector3( 5, 7, 2 ), Black );
	}

	protected override void OnUpdate()
	{
		if ( !_wheelFront.IsValid() )
		{
			Build();
			if ( !_wheelFront.IsValid() ) return;
		}
		// Spin the wheels with road speed.
		_wheelAngle += Bike.ForwardSpeed / WheelRadius * Time.Delta * (180f / MathF.PI);
		_wheelAngle %= 360f;
		var spin = Rotation.FromPitch( _wheelAngle );
		_wheelFront.LocalRotation = spin;
		_wheelRear.LocalRotation = spin;
	}
}
