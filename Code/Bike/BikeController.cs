namespace BashBlvd.Bike;

/// <summary>
/// Arcade bike riding: throttle, brake, steering, jumps, crashing and getting back on.
/// It never reads the keyboard or gamepad. Something else (player input, a computer rider,
/// later the network) writes <see cref="Input"/> and this script does the riding.
///
/// Needs a Rigidbody and a collider on the same object. The object's origin sits where the
/// wheels touch the ground. Visual parts go under <see cref="Visual"/> so they can lean and tilt
/// without affecting the physics shape.
/// </summary>
[Title( "Bike Controller" ), Category( "Bash Blvd/Bike" ), Icon( "two_wheeler" )]
public sealed class BikeController : Component, Component.ICollisionListener
{
	[RequireComponent] public Rigidbody Body { get; set; }

	/// <summary>The bike's model; leans into turns and tilts with the ground.</summary>
	[Property] public GameObject Visual { get; set; }

	/// <summary>The rider's model; thrown off in a crash.</summary>
	[Property] public GameObject Rider { get; set; }

	[Property, Group( "Speed" )] public float MaxSpeed { get; set; } = 4225f;           // ~240 mph
	[Property, Group( "Speed" )] public float Acceleration { get; set; } = 1100f;
	[Property, Group( "Speed" )] public float BrakeStrength { get; set; } = 2800f;
	/// <summary>Rear brake stopping power, as a fraction of the front brake.</summary>
	[Property, Group( "Speed" ), Range( 0f, 1f )] public float RearBrakePower { get; set; } = 0.6f;
	/// <summary>Grip left on the back wheel with the rear brake fully on (lower = slides more).</summary>
	[Property, Group( "Speed" ), Range( 0f, 1f )] public float RearBrakeGrip { get; set; } = 0.3f;
	/// <summary>Extra turning while sliding on the rear brake.</summary>
	[Property, Group( "Speed" ), Range( 0f, 1f )] public float RearBrakeTurnBoost { get; set; } = 0.4f;
	[Property, Group( "Speed" )] public float CoastDrag { get; set; } = 200f;
	[Property, Group( "Speed" )] public float ReverseSpeed { get; set; } = 250f;

	[Property, Group( "Steering" )] public float TurnRateSlow { get; set; } = 150f;      // degrees/sec at low speed
	[Property, Group( "Steering" )] public float TurnRateFast { get; set; } = 100f;       // degrees/sec at top speed
	[Property, Group( "Steering" )] public float Grip { get; set; } = 6f;                // how fast sideways slide is killed
	[Property, Group( "Steering" )] public float AirSteer { get; set; } = 0.35f;         // fraction of steering in the air

	/// <summary>Gravity multiplier while airborne (and while wrecked). Higher = shorter, punchier jumps.</summary>
	[Property, Group( "Air" ), Range( 1f, 4f )] public float AirGravity { get; set; } = 2.2f;
	[Property, Group( "Steering" )] public float MaxLean { get; set; } = 30f;

	/// <summary>Tyre grip while wobbling from a hit (normal grip is <see cref="Grip"/>). Lower = slides further.</summary>
	[Property, Group( "Hits" )] public float HitGrip { get; set; } = 0.8f;
	/// <summary>How hard the handlebars shake while wobbling (0 = not at all, 1 = full lock).</summary>
	[Property, Group( "Hits" ), Range( 0f, 1f )] public float WobbleSteer { get; set; } = 0.55f;
	/// <summary>Wobbles per second.</summary>
	[Property, Group( "Hits" )] public float WobbleRate { get; set; } = 5f;
	/// <summary>How much throttle you keep while wobbling.</summary>
	[Property, Group( "Hits" ), Range( 0f, 1f )] public float WobbleThrottle { get; set; } = 0.5f;

	/// <summary>Hits within <see cref="HitMemory"/> seconds that knock a rider off.</summary>
	[Property, Group( "Hits" )] public int HitsToWipeout { get; set; } = 5;
	/// <summary>How long each hit counts toward a wipeout before it wears off.</summary>
	[Property, Group( "Hits" )] public float HitMemory { get; set; } = 6f;

	/// <summary>How hard pulling back lifts the front wheel (degrees/sec², at full throttle).</summary>
	[Property, Group( "Wheelie" )] public float WheelieLift { get; set; } = 360f;
	/// <summary>Instant upward kick (degrees/sec) when you start pulling back, so the front pops up straight away.</summary>
	[Property, Group( "Wheelie" )] public float WheeliePop { get; set; } = 55f;
	/// <summary>How hard the front wheel wants to come back down (degrees/sec², when level).</summary>
	[Property, Group( "Wheelie" )] public float WheelieDrop { get; set; } = 180f;
	[Property, Group( "Wheelie" )] public float WheelieDamping { get; set; } = 2.5f;
	/// <summary>Past this angle you loop out and crash.</summary>
	[Property, Group( "Wheelie" )] public float WheelieLoopOut { get; set; } = 78f;
	/// <summary>Slowest speed you can pull a wheelie at (inches/sec).</summary>
	[Property, Group( "Wheelie" )] public float WheelieMinSpeed { get; set; } = 250f;
	/// <summary>Fraction of normal steering while the front wheel is up.</summary>
	[Property, Group( "Wheelie" ), Range( 0f, 1f )] public float WheelieSteer { get; set; } = 0.4f;

	/// <summary>How hard pushing forward brings the front wheel down out of a wheelie (degrees/sec²).</summary>
	[Property, Group( "Wheelie" )] public float WheelieNoseDown { get; set; } = 420f;
	/// <summary>How fast you can tilt the bike nose-up or nose-down in the air (degrees/sec).</summary>
	[Property, Group( "Air" )] public float AirPitchRate { get; set; } = 110f;
	[Property, Group( "Air" )] public float MaxAirPitch { get; set; } = 60f;

	/// <summary>Distance from the bike's centre to each wheel, used for ground checks.</summary>
	[Property, Group( "Shape" )] public float WheelOffset { get; set; } = 26f;

	/// <summary>Losing this much speed (inches/sec) in one physics tick counts as a crash.</summary>
	[Property, Group( "Crash" )] public float CrashSpeedLoss { get; set; } = 550f;
	[Property, Group( "Crash" )] public float RespawnDelay { get; set; } = 2.5f;
	/// <summary>Falling below this height respawns you.</summary>
	[Property, Group( "Crash" )] public float KillHeight { get; set; } = -500f;

	/// <summary>Off the road your top speed is cut to this fraction of <see cref="MaxSpeed"/>.</summary>
	[Property, Group( "Off Road" ), Range( 0.1f, 1f )] public float OffRoadSpeedFactor { get; set; } = 0.45f;
	/// <summary>How hard the grass slows you down when you're over the off-road top speed.</summary>
	[Property, Group( "Off Road" )] public float OffRoadDrag { get; set; } = 1400f;

	/// <summary>What the rider wants this tick. Written by an input source.</summary>
	public BikeInput Input { get; set; }

	/// <summary>Held in place, e.g. during the race countdown. Input is ignored.</summary>
	public bool Frozen { get; set; }

	public bool IsOffRoad { get; private set; }

	// --- Multiplayer: the owner's game writes these; everyone else's game reads them to draw the bike ---
	[Sync] public float NetSteer { get; set; }
	[Sync] public float NetThrottle { get; set; }
	[Sync] public float NetWheelie { get; set; }
	[Sync] public float NetAirPitch { get; set; }
	[Sync] public float NetWobble { get; set; }
	[Sync] public Vector3 NetGroundNormal { get; set; } = Vector3.Up;
	[Sync] public int NetRecentHits { get; set; }
	[Sync] public bool NetStaggered { get; set; }

	/// <summary>Steering and throttle as seen by everyone (the owner's real input, or the synced copy).</summary>
	public float SteerAmount => IsProxy ? NetSteer : Input.Steer;
	public float ThrottleAmount => IsProxy ? NetThrottle : Input.Throttle;

	/// <summary>How far the front wheel is up, in degrees (0 = both wheels down).</summary>
	public float WheelieAngle => IsProxy ? NetWheelie : _wheelie;
	public float AirPitchAngle => IsProxy ? NetAirPitch : _airPitch;
	public bool IsWheelie => WheelieAngle > 12f;
	/// <summary>How long the current wheelie has been held (seconds).</summary>
	public float WheelieTime => _wheelieTime;

	/// <summary>Fired when a wheelie comes back down safely: (bike, seconds held).</summary>
	public event Action<BikeController, float> OnWheelieLanded;

	/// <summary>True while wobbling from a punch or kick.</summary>
	public bool IsStaggered => IsProxy ? NetStaggered : _staggerLeft > 0f;

	/// <summary>Hits that still count toward a wipeout (they wear off after <see cref="HitMemory"/> seconds).</summary>
	public int RecentHits
	{
		get
		{
			if ( IsProxy ) return NetRecentHits;
			while ( _hitTimes.Count > 0 && Time.Now - _hitTimes.Peek() > HitMemory ) _hitTimes.Dequeue();
			return _hitTimes.Count;
		}
	}

	/// <summary>0 = fresh, 1 = one more hit and you're off.</summary>
	public float Daze => HitsToWipeout <= 1 ? 0f : (RecentHits / (float)(HitsToWipeout - 1)).Clamp( 0f, 1f );
	[Sync] public bool IsCrashed { get; set; }
	public bool IsGrounded { get; private set; }
	/// <summary>Speed along the bike's facing direction, inches/sec. Negative when reversing.</summary>
	[Sync] public float ForwardSpeed { get; set; }
	/// <summary>0 at a standstill, 1 at top speed.</summary>
	public float SpeedFraction => (MathF.Abs( ForwardSpeed ) / MaxSpeed).Clamp( 0f, 1f );
	public float Yaw => IsProxy ? WorldRotation.Yaw() : _yaw;

	/// <summary>Fired when this bike crashes (for sounds, scoring, AI and so on later).</summary>
	public event Action<BikeController> OnCrashed;
	public event Action<BikeController> OnRespawned;

	private float _yaw;
	private float _lean;
	private Vector3 _pendingShove;
	private float _wheelie, _wheelieRate, _wheelieTime;
	private float _airPitch; // nose up (+) / down (-) while in the air, degrees
	private readonly Queue<float> _hitTimes = new();
	private float _staggerLeft, _staggerLength, _staggerClock;
	private Vector3 _groundNormal = Vector3.Up;
	private Vector3 _lastVelocity;
	private TimeSince _sinceCrash;
	private GameObject _flyingRider; // local copy of the rider thrown off in a crash

	// Recent safe spots, so a respawn puts you back a little before the crash.
	private readonly Queue<(Vector3 Pos, float Yaw)> _safeSpots = new();
	private TimeSince _sinceSafeSample;
	private (Vector3 Pos, float Yaw) _startSpot;
	private BashBlvd.Race.RaceTrack _track;

	protected override void OnAwake()
	{
		// Grab these before anything else can move the bike: the race manager may line bikes up
		// (and reset riders) before this bike's OnStart runs.
		_yaw = WorldRotation.Yaw();
		_startSpot = (WorldPosition, _yaw);
	}

	protected override void OnStart()
	{
		_track = Scene.Get<BashBlvd.Race.RaceTrack>();
		LockUpright( true );
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;
		Simulate();
		Publish();
	}

	/// <summary>Send what other players need to draw this bike.</summary>
	private void Publish()
	{
		NetSteer = Input.Steer;
		NetThrottle = Input.Throttle;
		NetWheelie = _wheelie;
		NetAirPitch = _airPitch;
		NetGroundNormal = _groundNormal;
		NetStaggered = _staggerLeft > 0f;
		NetRecentHits = RecentHits;
		NetWobble = _staggerLeft > 0f
			? MathF.Sin( _staggerClock * WobbleRate * MathF.PI * 2f ) * 25f * (_staggerLeft / _staggerLength).Clamp( 0f, 1f )
			: 0f;
	}

	private void Simulate()
	{
		if ( Frozen )
		{
			// Stay put on the start line, but let gravity settle the bike onto the ground.
			Body.Velocity = Vector3.Up * MathF.Min( Body.Velocity.z, 0f );
			_lastVelocity = Body.Velocity;
			ForwardSpeed = 0;
			// Keep the throttle (so the engine can rev on the start line) but drop everything else.
			Input = new BikeInput { Throttle = Input.Throttle };
			return;
		}

		var input = Input;
		if ( input.Respawn )
		{
			Input = input with { Respawn = false };
			Respawn();
			return;
		}

		if ( IsCrashed )
		{
			if ( _sinceCrash > RespawnDelay ) Respawn();
			return;
		}

		if ( WorldPosition.z < KillHeight )
		{
			Respawn();
			return;
		}

		float dt = Time.Delta;
		var velocity = Body.Velocity;

		// --- Crash check: did we just slam into something? ---
		var lastFlat = _lastVelocity.WithZ( 0 );
		var nowFlat = velocity.WithZ( 0 );
		if ( lastFlat.Length > CrashSpeedLoss )
		{
			float speedAlongOldDirection = Vector3.Dot( nowFlat, lastFlat.Normal );
			if ( lastFlat.Length - speedAlongOldDirection > CrashSpeedLoss )
			{
				Crash( -lastFlat * 0.3f );
				return;
			}
		}

		// --- Hit wobble: apply any shove (after the crash check, so a shove never counts as a crash) ---
		if ( _pendingShove != Vector3.Zero )
		{
			velocity += _pendingShove;
			nowFlat = velocity.WithZ( 0 );
			_pendingShove = Vector3.Zero;
		}
		float wobble = 0f;
		if ( _staggerLeft > 0f )
		{
			_staggerLeft -= dt;
			_staggerClock += dt;
			float fade = (_staggerLeft / _staggerLength).Clamp( 0f, 1f );
			wobble = MathF.Sin( _staggerClock * WobbleRate * MathF.PI * 2f ) * fade;
			input = input with
			{
				Steer = (input.Steer * 0.3f + wobble * WobbleSteer).Clamp( -1f, 1f ),
				Throttle = input.Throttle * WobbleThrottle,
			};
		}

		// --- Ground check ---
		// One probe under each wheel, so the bike knows it's on a slope as soon as the front wheel reaches it.
		var facing = Rotation.FromYaw( _yaw ).Forward;
		var normalSum = Vector3.Zero;
		int hits = 0;
		foreach ( var offset in new[] { WheelOffset, -WheelOffset } )
		{
			var probe = WorldPosition + facing * offset;
			var tr = Scene.Trace.Ray( probe + Vector3.Up * 24f, probe + Vector3.Down * 14f )
				.IgnoreGameObjectHierarchy( GameObject )
				.WithoutTags( "prop" )
				.Run();
			if ( tr.Hit && !tr.StartedSolid && tr.Normal.z > 0.6f )
			{
				normalSum += tr.Normal;
				hits++;
			}
		}
		IsGrounded = hits > 0;
		_groundNormal = IsGrounded ? normalSum.Normal : Vector3.Up;

		// --- Wheelie: pull back to lift the front, balance it or loop out ---
		{
			bool canLift = IsGrounded && ForwardSpeed > WheelieMinSpeed && !IsStaggered;
			if ( _wheelie <= 0f && canLift && input.Wheelie > 0.05f )
			{
				// Starting a wheelie: pop the front up straight away.
				_wheelieRate = WheeliePop * input.Wheelie * (0.5f + 0.5f * input.Throttle);
				_wheelie = 0.01f;
			}
			if ( _wheelie > 0f )
			{
				float a = _wheelie.DegreeToRadian();
				float lift = canLift ? WheelieLift * input.Wheelie * (0.5f + 0.5f * input.Throttle) : 0f;
				float accel = lift - WheelieDrop * MathF.Cos( a ) - WheelieDamping * _wheelieRate - WheelieNoseDown * input.NoseDown;
				_wheelieRate += accel * dt;
				_wheelie += _wheelieRate * dt;

				if ( _wheelie <= 0f )
				{
					// Front wheel back down.
					if ( _wheelieTime > 0.3f ) OnWheelieLanded?.Invoke( this, _wheelieTime );
					_wheelie = _wheelieRate = _wheelieTime = 0f;
				}
				else if ( _wheelie > WheelieLoopOut )
				{
					// Looped out over the back.
					_wheelie = _wheelieRate = _wheelieTime = 0f;
					Crash( -Rotation.FromYaw( _yaw ).Forward * 300f );
					return;
				}
				else if ( _wheelie > 12f )
				{
					_wheelieTime += dt;
				}
			}
			if ( _wheelie > 12f ) input = input with { Steer = input.Steer * WheelieSteer };
		}

		// --- In the air: pull back to lift the nose, push forward to drop it ---
		if ( !IsGrounded )
			_airPitch = (_airPitch + (input.Wheelie - input.NoseDown) * AirPitchRate * dt).Clamp( -MaxAirPitch, MaxAirPitch );
		else
			_airPitch = MathX.Lerp( _airPitch, 0f, 1f - MathF.Exp( -10f * dt ) ); // settle onto the ground

		// --- Steering ---
		var flatForward = Rotation.FromYaw( _yaw ).Forward;
		ForwardSpeed = Vector3.Dot( nowFlat, flatForward );
		float speedFrac = SpeedFraction;
		float turnRate = MathX.Lerp( TurnRateSlow, TurnRateFast, speedFrac );
		float canTurn = (MathF.Abs( ForwardSpeed ) / 150f).Clamp( 0f, 1f ); // can't spin on the spot
		float steerSign = ForwardSpeed >= 0 ? 1f : -1f;                       // reversing steers like a car
		float airFactor = IsGrounded ? 1f : AirSteer;
		float slideTurn = IsGrounded ? 1f + RearBrakeTurnBoost * input.RearBrake : 1f;
		_yaw += input.Steer * turnRate * canTurn * steerSign * airFactor * slideTurn * dt;
		WorldRotation = Rotation.FromYaw( _yaw );
		Body.AngularVelocity = Vector3.Zero;
		flatForward = Rotation.FromYaw( _yaw ).Forward;

		// --- Throttle / brake ---
		if ( IsGrounded )
		{
			// Work in the plane of the ground so slopes don't eat speed.
			var n = _groundNormal;
			var groundForward = (flatForward - n * Vector3.Dot( flatForward, n )).Normal;
			var planeVelocity = velocity - n * Vector3.Dot( velocity, n );
			float fwd = Vector3.Dot( planeVelocity, groundForward );
			var sideways = planeVelocity - groundForward * fwd;

			IsOffRoad = _track.IsValid() && _track.IsOffRoad( WorldPosition );
			float topSpeed = IsOffRoad ? MaxSpeed * OffRoadSpeedFactor : MaxSpeed;

			bool braking = input.Brake > 0.01f || input.RearBrake > 0.01f;
			if ( braking )
			{
				// Brakes always win, even with the gas held down.
				float force = BrakeStrength * (input.Brake + RearBrakePower * input.RearBrake);
				if ( fwd > 20f )
					fwd = MathF.Max( fwd - force * dt, 0f );
				else if ( input.Throttle <= 0.01f )
					fwd = MathF.Max( fwd - Acceleration * 0.5f * MathF.Max( input.Brake, input.RearBrake ) * dt, -ReverseSpeed );
				else
					fwd = MathF.Max( fwd, 0f ); // gas + brake at a standstill: hold still
			}
			else if ( fwd > topSpeed )
			{
				// Grass (or anything else that lowers the top speed) drags you down to it.
				fwd = MathF.Max( fwd - OffRoadDrag * dt, topSpeed );
			}
			else if ( input.Throttle > 0.01f )
			{
				// Slightly less push near top speed so it feels like it tops out rather than hits a wall.
				float push = Acceleration * input.Throttle * (1f - 0.35f * (fwd / MaxSpeed).Clamp( 0f, 1f ));
				fwd = MathF.Min( fwd + push * dt, topSpeed );
			}
			else
			{
				fwd = fwd > 0 ? MathF.Max( fwd - CoastDrag * dt, 0f ) : MathF.Min( fwd + CoastDrag * dt, 0f );
			}

			// Tyres grip: sideways slide fades away quickly.
			float grip = IsStaggered ? HitGrip : Grip;
			grip *= MathX.Lerp( 1f, RearBrakeGrip, input.RearBrake ); // rear brake lets the back step out
			sideways *= MathF.Exp( -grip * dt );

			// Velocity follows the ground's slope, so ramps send you up (and off the end into the air).
			// Keep any into-the-ground speed so we stay planted; drop away-from-ground speed that would make us hop.
			float down = MathF.Min( Vector3.Dot( velocity, n ), 0f );
			velocity = groundForward * fwd + sideways + n * down;
			ForwardSpeed = fwd;
		}

		Body.Velocity = velocity;
		Body.GravityScale = IsGrounded ? 1f : AirGravity;
		_lastVelocity = velocity;

		// --- Remember safe spots for respawning ---
		if ( IsGrounded && _sinceSafeSample > 0.25f )
		{
			_sinceSafeSample = 0;
			_safeSpots.Enqueue( (WorldPosition, _yaw) );
			while ( _safeSpots.Count > 6 ) _safeSpots.Dequeue(); // ~1.5 seconds of history
		}
	}

	protected override void OnUpdate()
	{
		// Other players' bikes are moved by the network, not by physics on this PC.
		if ( Body.IsValid() && Body.MotionEnabled == IsProxy ) Body.MotionEnabled = !IsProxy;

		if ( !Visual.IsValid() || IsCrashed ) return;

		// Lean into turns (more at speed), wobble after a hit, and tilt to match the ground.
		float targetLean = -SteerAmount * MaxLean * SpeedFraction + (IsProxy ? NetWobble : LocalWobble());
		_lean = MathX.Lerp( _lean, targetLean, 1f - MathF.Exp( -8f * Time.Delta ) );

		var ground = IsProxy ? NetGroundNormal : _groundNormal;
		var forward = Rotation.FromYaw( Yaw ).Forward;
		var groundForward = (forward - ground * Vector3.Dot( forward, ground )).Normal;
		var wheelie = Rotation.FromPitch( -(WheelieAngle + AirPitchAngle) );
		var target = Rotation.LookAt( groundForward, ground ) * Rotation.FromRoll( _lean ) * wheelie;
		Visual.WorldRotation = Rotation.Slerp( Visual.WorldRotation, target, 1f - MathF.Exp( -12f * Time.Delta ) );
		// Pivot the wheelie around the rear tyre's contact patch so the back wheel stays on the road.
		var pivot = new Vector3( -WheelOffset - 4f, 0f, 0f );
		Visual.LocalPosition = pivot - wheelie * pivot;
	}

	private float LocalWobble()
	{
		if ( _staggerLeft <= 0f ) return 0f;
		float fade = (_staggerLeft / _staggerLength).Clamp( 0f, 1f );
		return MathF.Sin( _staggerClock * WobbleRate * MathF.PI * 2f ) * 25f * fade;
	}

	/// <summary>Riding into a tree, a pylon or a car always knocks you off, however fast or glancing.</summary>
	public void OnCollisionStart( Collision collision )
	{
		if ( IsProxy || IsCrashed || Frozen ) return;
		var other = collision.Other.GameObject;
		if ( other.IsValid() && (other.Tags.Has( "tree" ) || other.Tags.Has( "pylon" ) || other.Tags.Has( "vehicle" )) )
			Crash( -Rotation.FromYaw( _yaw ).Forward * MathF.Max( 200f, ForwardSpeed * 0.3f ) );
	}

	public void OnCollisionUpdate( Collision collision ) { }
	public void OnCollisionStop( CollisionStop collision ) { }

	/// <summary>
	/// Get hit: shoved sideways, tyres lose grip and the bars wobble for a moment, but you stay on.
	/// Punches and kicks use this. If the shove sends you into a tree, that's a crash as normal.
	/// </summary>
	/// <summary>
	/// A punch or kick from another rider. Sent to whichever game owns this bike, which decides
	/// wobble or wipeout and then tells everyone what happened.
	/// </summary>
	[Rpc.Owner]
	public void ReceiveHit( Guid attackerId, int attackType, Vector3 shove, float seconds )
	{
		bool knockedOut = Stagger( shove, seconds );
		Components.Get<BikeCombat>()?.AnnounceHit( attackerId, attackType, knockedOut );
	}

	/// <returns>True if the hit knocked the rider off.</returns>
	public bool Stagger( Vector3 shove, float seconds )
	{
		if ( IsCrashed ) return false;

		// Hit while up on the back wheel: straight off.
		if ( _wheelie > 5f )
		{
			_hitTimes.Clear();
			Crash( shove.WithZ( 0 ) * 0.8f );
			return true;
		}

		// Too many hits in a short time: off you go.
		_hitTimes.Enqueue( Time.Now );
		if ( RecentHits >= HitsToWipeout )
		{
			_hitTimes.Clear();
			Crash( shove.WithZ( 0 ) * 0.8f );
			return true;
		}

		_pendingShove += shove.WithZ( 0 );
		_staggerLength = MathF.Max( seconds, 0.1f );
		_staggerLeft = _staggerLength;
		_staggerClock = 0f;
		return false;
	}

	/// <summary>
	/// Knock the rider off. Hitting walls, trees and so on calls this automatically.
	/// </summary>
	public void Crash( Vector3 knock )
	{
		// Only the bike's owner decides it crashed; everyone else is told.
		if ( IsProxy || IsCrashed ) return;
		IsCrashed = true;
		_wheelie = _wheelieRate = _wheelieTime = _airPitch = 0f;
		_sinceCrash = 0;

		var vel = Body.Velocity;

		// Let the bike tumble freely.
		LockUpright( false );
		Body.GravityScale = AirGravity;
		Body.Velocity = vel * 0.5f + knock + Vector3.Up * 150f;
		Body.AngularVelocity = new Vector3( Game.Random.Float( -6, 6 ), Game.Random.Float( -6, 6 ), Game.Random.Float( -3, 3 ) );

		CrashEffects( knock, vel );
	}

	/// <summary>On every player's screen: hide the seated rider and throw a copy of them off the bike.</summary>
	[Rpc.Broadcast]
	private void CrashEffects( Vector3 knock, Vector3 bikeVelocity )
	{
		if ( Rider.IsValid() && !_flyingRider.IsValid() )
		{
			_flyingRider = Rider.Clone( Rider.WorldTransform );
			_flyingRider.NetworkMode = NetworkMode.Never;
			_flyingRider.Name = "Thrown Rider";
			var box = _flyingRider.Components.GetOrCreate<BoxCollider>();
			box.Scale = new Vector3( 20, 24, 50 );
			box.Center = new Vector3( 0, 0, 25 );
			var rb = _flyingRider.Components.GetOrCreate<Rigidbody>();
			rb.MassOverride = 60f;
			rb.GravityScale = AirGravity;
			rb.Velocity = bikeVelocity * 0.9f + knock + Vector3.Up * 350f;
			rb.AngularVelocity = new Vector3( Game.Random.Float( -8, 8 ), Game.Random.Float( -8, 8 ), 0 );
			Rider.Enabled = false;
		}

		OnCrashed?.Invoke( this );
	}

	/// <summary>On every player's screen: put the rider back on the bike.</summary>
	[Rpc.Broadcast]
	private void RespawnEffects()
	{
		if ( _flyingRider.IsValid() ) _flyingRider.Destroy();
		_flyingRider = null;
		if ( Rider.IsValid() ) Rider.Enabled = true;
		if ( Visual.IsValid() ) Visual.WorldRotation = WorldRotation;
		OnRespawned?.Invoke( this );
	}

	/// <summary>Put the rider back on the bike at the last safe spot.</summary>
	public void Respawn()
	{
		// On a race course: back onto the road a little behind where you were, facing the right way.
		if ( _track.IsValid() && _track.Path.Count > 1 )
		{
			var (distance, side) = _track.Locate( WorldPosition );
			float d = MathF.Max( distance - 400f, _track.StartDistance );
			float lane = side.Clamp( -_track.RoadWidth * 0.3f, _track.RoadWidth * 0.3f );
			var (_, roadYaw) = _track.GetPointAt( d );
			RespawnAt( _track.GetPointAt( d, lane ), roadYaw );
			return;
		}

		var spot = _safeSpots.Count > 0 ? _safeSpots.Peek() : _startSpot;
		RespawnAt( spot.Pos, spot.Yaw );
	}

	/// <summary>Put the rider back on the bike at a chosen spot (used for race restarts).</summary>
	public void RespawnAt( Vector3 position, float yaw )
	{
		if ( IsProxy ) return;
		IsCrashed = false;
		_wheelie = _wheelieRate = _wheelieTime = _airPitch = 0f;
		_staggerLeft = 0f;
		_hitTimes.Clear();
		_pendingShove = Vector3.Zero;
		_safeSpots.Clear();
		_yaw = yaw;
		_lean = 0;
		_lastVelocity = Vector3.Zero;
		ForwardSpeed = 0;

		// Land on whatever surface is there (a hill or ramp may sit above the spot).
		var snap = Scene.Trace.Ray( position + Vector3.Up * 800f, position + Vector3.Down * 200f )
			.IgnoreGameObjectHierarchy( GameObject )
			.WithoutTags( "prop", "bike" )
			.Run();
		if ( snap.Hit && !snap.StartedSolid ) position = snap.HitPosition;

		LockUpright( true );
		Body.GravityScale = 1f;
		WorldPosition = position + Vector3.Up * 4f;
		WorldRotation = Rotation.FromYaw( yaw );
		Body.Velocity = Vector3.Zero;
		Body.AngularVelocity = Vector3.Zero;

		RespawnEffects();
	}

	private void LockUpright( bool locked )
	{
		Body.Locking = new PhysicsLock { Pitch = locked, Roll = locked };
	}
}
