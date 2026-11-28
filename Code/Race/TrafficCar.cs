namespace BashBlvd.Race;

public enum TrafficRoute
{
	/// <summary>Drives along the race road in a lane (with the race, or oncoming).</summary>
	AlongRoad,
	/// <summary>Drives back and forth across the race road at an intersection.</summary>
	Crossing,
}

/// <summary>
/// A car on the road. Hitting one wipes you out. Moved by the host; everyone else's game just sees it.
/// The look is built from simple shapes when the game starts (placeholder until there's a real car model).
/// </summary>
[Title( "Traffic Car" ), Category( "Bash Blvd/Race" ), Icon( "directions_car" )]
public sealed class TrafficCar : Component
{
	[Property] public TrafficRoute Route { get; set; } = TrafficRoute.AlongRoad;

	/// <summary>Speed in inches/sec (1300 ≈ 75 mph).</summary>
	[Property] public float Speed { get; set; } = 1300f;

	[Property] public Color Paint { get; set; } = new( 0.2f, 0.4f, 0.9f );

	/// <summary>Along the road: sideways lane position (+ is left of the centre line).</summary>
	[Property, Group( "Along Road" )] public float Lane { get; set; } = -170f;
	/// <summary>Along the road: driving toward the riders instead of with them.</summary>
	[Property, Group( "Along Road" )] public bool Oncoming { get; set; }
	/// <summary>Along the road: where it starts (distance along the course).</summary>
	[Property, Group( "Along Road" )] public float StartDistance { get; set; }

	/// <summary>Crossing: the two ends of the cross road it drives between.</summary>
	[Property, Group( "Crossing" )] public Vector3 CrossFrom { get; set; }
	[Property, Group( "Crossing" )] public Vector3 CrossTo { get; set; }
	/// <summary>Crossing: how far along its trip it starts (0-1), so cars on the same cross road are spread out.</summary>
	[Property, Group( "Crossing" ), Range( 0f, 1f )] public float CrossPhase { get; set; }

	private RaceTrack _track;
	private float _distance;
	private float _crossT;

	protected override void OnAwake()
	{
		Tags.Add( "vehicle" );
		BuildLook();

		var box = Components.GetOrCreate<BoxCollider>();
		box.Scale = new Vector3( 190f, 84f, 62f );
		box.Center = new Vector3( 0f, 0f, 36f );
		var body = Components.GetOrCreate<Rigidbody>();
		body.MotionEnabled = false; // moved by code, pushes riders aside like a solid object
	}

	protected override void OnStart()
	{
		_track = Scene.Get<RaceTrack>();
		_distance = StartDistance;
		_crossT = CrossPhase;
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;
		float dt = Time.Delta;

		if ( Route == TrafficRoute.AlongRoad )
		{
			if ( !_track.IsValid() || _track.Path.Count < 2 ) return;
			_distance += Speed * dt * (Oncoming ? -1f : 1f);

			// Loop between start and finish.
			float lo = _track.StartDistance + 300f, hi = _track.FinishDistance - 300f;
			bool wrapped = false;
			if ( _distance > hi ) { _distance = lo; wrapped = true; }
			if ( _distance < lo ) { _distance = hi; wrapped = true; }

			var (_, yaw) = _track.GetPointAt( _distance );
			var pos = OnGround( _track.GetPointAt( _distance, Lane ) );
			Place( pos, yaw + (Oncoming ? 180f : 0f), wrapped );
		}
		else
		{
			var trip = CrossTo - CrossFrom;
			float length = trip.Length;
			if ( length < 1f ) return;
			_crossT += Speed * dt / length;
			bool wrapped = _crossT >= 1f;
			_crossT %= 1f;
			var pos = OnGround( CrossFrom + trip * _crossT );
			Place( pos, Rotation.LookAt( trip.WithZ( 0 ).Normal ).Yaw(), wrapped );
		}
	}

	protected override void OnUpdate()
	{
		// A code reload can throw away the built look; put it back.
		if ( !GameObject.Children.Any( c => c.Name == "Car Model" ) ) BuildLook();
	}

	private Vector3 OnGround( Vector3 p )
	{
		var tr = Scene.Trace.Ray( p.WithZ( 800f ), p.WithZ( -200f ) )
			.WithoutTags( "vehicle", "bike", "prop", "tree" )
			.Run();
		return tr.Hit ? tr.HitPosition : p.WithZ( 0f );
	}

	private void Place( Vector3 pos, float yaw, bool teleported )
	{
		WorldPosition = pos;
		WorldRotation = Rotation.FromYaw( yaw );
		if ( teleported && GameObject.Network.Active ) GameObject.Network.ClearInterpolation();
	}

	// ---------------------------------------------------------------- look

	private void BuildLook()
	{
		if ( GameObject.Children.Any( c => c.Name == "Car Model" ) ) return;
		var root = new GameObject( GameObject, true, "Car Model" );
		root.Flags |= GameObjectFlags.NotSaved;

		var box = Model.Load( "models/dev/box.vmdl" );
		var wheel = Model.Load( "models/citizen_props/wheel01.vmdl" );
		var mat = Material.Load( "materials/default.vmat" );
		var glass = new Color( 0.15f, 0.2f, 0.25f );
		var dark = new Color( 0.08f, 0.08f, 0.09f );
		var lamp = new Color( 1f, 0.95f, 0.75f );
		var tail = new Color( 0.9f, 0.1f, 0.1f );

		void Part( string name, Model model, float modelSize, Vector3 pos, Vector3 size, Color tint, bool keepMaterial = false )
		{
			var go = new GameObject( root, true, name );
			go.LocalPosition = pos;
			go.LocalScale = size / modelSize;
			var r = go.Components.Create<ModelRenderer>();
			r.Model = model;
			if ( !keepMaterial ) r.MaterialOverride = mat;
			r.Tint = tint;
		}

		Part( "Body", box, 50f, new Vector3( 0, 0, 30 ), new Vector3( 190, 80, 34 ), Paint );
		Part( "Cabin", box, 50f, new Vector3( -12, 0, 60 ), new Vector3( 100, 72, 30 ), glass );
		Part( "Roof", box, 50f, new Vector3( -12, 0, 76 ), new Vector3( 92, 70, 4 ), Paint );
		Part( "Bumper F", box, 50f, new Vector3( 96, 0, 20 ), new Vector3( 6, 82, 12 ), dark );
		Part( "Bumper R", box, 50f, new Vector3( -96, 0, 20 ), new Vector3( 6, 82, 12 ), dark );
		Part( "Lamp L", box, 50f, new Vector3( 96, 28, 34 ), new Vector3( 4, 16, 8 ), lamp );
		Part( "Lamp R", box, 50f, new Vector3( 96, -28, 34 ), new Vector3( 4, 16, 8 ), lamp );
		Part( "Tail L", box, 50f, new Vector3( -96, 28, 34 ), new Vector3( 4, 16, 8 ), tail );
		Part( "Tail R", box, 50f, new Vector3( -96, -28, 34 ), new Vector3( 4, 16, 8 ), tail );
		foreach ( var x in new[] { 60f, -60f } )
			foreach ( var y in new[] { 40f, -40f } )
				Part( "Wheel", wheel, 42.3f, new Vector3( x, y, 15 ), new Vector3( 30, 16, 30 ), Color.White, keepMaterial: true );
	}
}
