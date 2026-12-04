using BashBlvd.Race;

namespace BashBlvd.Bike;

/// <summary>
/// Chase camera that follows a bike from behind. Put it on the object with the CameraComponent.
/// Widens the view at speed, and keeps watching the wreck when you crash.
/// The right stick (or mouse) swings the camera around the bike; it eases back behind after a moment.
/// Holding Look Back (right stick click, or B) shows the view behind you.
/// </summary>
[Title( "Bike Camera" ), Category( "Bash Blvd/Bike" ), Icon( "videocam" )]
public sealed class BikeCamera : Component
{
	[Property] public BikeController Target { get; set; }

	[Property] public float Distance { get; set; } = 230f;
	[Property] public float Height { get; set; } = 95f;
	[Property] public float LookAhead { get; set; } = 120f;
	/// <summary>How tightly the camera sticks behind the bike. Higher = snappier.</summary>
	[Property] public float FollowSharpness { get; set; } = 6f;
	[Property] public float BaseFov { get; set; } = 70f;
	[Property] public float FastFov { get; set; } = 90f;

	/// <summary>At top speed the camera drops to this fraction of <see cref="Height"/>, so the road rushes past closer.</summary>
	[Property, Range( 0.3f, 1f )] public float FastHeightFactor { get; set; } = 0.75f;

	/// <summary>How much the camera rattles at top speed (inches). 0 = none.</summary>
	[Property] public float SpeedShake { get; set; } = 0.8f;

	/// <summary>How fast the right stick / mouse swings the camera round.</summary>
	[Property, Group( "Orbit" )] public float OrbitSpeed { get; set; } = 1.5f;
	/// <summary>Gamepad: how fast the camera spins round the bike with the right stick held fully over (degrees/sec).</summary>
	[Property, Group( "Orbit" )] public float StickSpinSpeed { get; set; } = 240f;
	/// <summary>Gamepad: how fast the camera snaps back behind when you let go of the right stick.</summary>
	[Property, Group( "Orbit" )] public float StickReturnSpeed { get; set; } = 14f;
	/// <summary>Mouse: seconds after you stop moving before the camera drifts back behind the bike.</summary>
	[Property, Group( "Orbit" )] public float OrbitReturnDelay { get; set; } = 1.2f;
	[Property, Group( "Orbit" )] public float OrbitReturnSpeed { get; set; } = 3f;
	/// <summary>How far you can tilt the camera down (negative) and up, in degrees.</summary>
	[Property, Group( "Orbit" )] public Vector2 OrbitPitchRange { get; set; } = new( -20f, 80f );

	/// <summary>Garage screen: where the camera sits to show off your rider (forward, left, up from the bike).</summary>
	[Property, Group( "Garage" )] public Vector3 GarageCameraOffset { get; set; } = new( 150f, 125f, 60f );
	/// <summary>Garage screen: pushes your rider over to the right of the screen, clear of the menu.</summary>
	[Property, Group( "Garage" )] public float GarageFrameShift { get; set; } = 55f;
	[Property, Group( "Garage" )] public float GarageFov { get; set; } = 55f;

	/// <summary>Garage screen: closest and furthest the camera can zoom (distance from the rider).</summary>
	[Property, Group( "Garage" )] public Vector2 GarageZoomRange { get; set; } = new( 90f, 320f );

	private RaceManager _race;
	private bool _wasGarage;
	private float _garageYaw, _garagePitch, _garageZoom = 1f;

	/// <summary>Zoom the garage camera in (positive) or out (negative), one mouse-wheel notch at a time.</summary>
	public void GarageZoom( float notches ) => _garageZoom -= notches * 0.08f;

	/// <summary>Spin the garage camera around the rider (degrees).</summary>
	public void GarageOrbit( float yaw, float pitch )
	{
		_garageYaw = MathX.DeltaDegrees( 0f, _garageYaw - yaw );
		_garagePitch = (_garagePitch + pitch).Clamp( -15f, 60f );
	}

	private float _orbitYaw, _orbitPitch;
	private TimeSince _sinceOrbitInput = 999f;
	private bool _wasLookingBack;

	private CameraComponent _camera;
	private float _yaw;
	private Vector3 _shakeOffset;
	private Vector3 _offset;
	private float _bikeZ;

	protected override void OnStart()
	{
		_camera = Components.Get<CameraComponent>();
		if ( Target.IsValid() )
		{
			_yaw = Target.Yaw;
			_bikeZ = Target.WorldPosition.z;
			_offset = -Rotation.FromYaw( _yaw ).Forward * Distance + Vector3.Up * Height;
		}
	}

	protected override void OnUpdate()
	{
		// Follow the bike ridden by the player at this PC (in multiplayer it spawns after the game starts).
		if ( !Target.IsValid() || Target.IsProxy )
		{
			var mine = Scene.GetAllComponents<PlayerBikeInput>().FirstOrDefault( p => !p.IsProxy )?.Bike;
			if ( !mine.IsValid() ) return;
			Target = mine;
			_yaw = Target.Yaw;
			_bikeZ = Target.WorldPosition.z;
			_offset = -Rotation.FromYaw( _yaw ).Forward * Distance + Vector3.Up * Height;
			WorldPosition = Target.WorldPosition + _offset;
		}

		// Garage screen: a showroom view of your rider and bike.
		_race ??= Scene.Get<RaceManager>();
		if ( _race.IsValid() && _race.State == RaceState.Garage )
		{
			ShowroomView();
			_wasGarage = true;
			return;
		}
		if ( _wasGarage )
		{
			// Leaving the garage: jump back behind the bike.
			_wasGarage = false;
			_yaw = Target.Yaw;
			_bikeZ = Target.WorldPosition.z;
			_offset = -Rotation.FromYaw( _yaw ).Forward * Distance + Vector3.Up * Height;
			_orbitYaw = _orbitPitch = 0f;
			_shakeOffset = Vector3.Zero;
			WorldPosition = Target.WorldPosition + _offset;
		}

		// Undo last frame's shake so it doesn't build up in the smoothing.
		WorldPosition -= _shakeOffset;
		_shakeOffset = Vector3.Zero;

		var bikePos = Target.WorldPosition;
		float dt = Time.Delta;

		if ( !Target.IsCrashed )
		{
			// Swing round smoothly to sit behind the bike.
			_yaw = _yaw.LerpDegreesTo( Target.Yaw, 1f - MathF.Exp( -FollowSharpness * dt ) );
		}

		// --- Player camera controls ---
		// Gamepad: the right stick points the camera (push right = look right); let go and it snaps back behind.
		// Mouse: drag the view round; it drifts back behind after a moment.
		var look = Input.AnalogLook;
		bool steering = false;
		if ( Input.UsingController )
		{
			float sx = Input.GetAnalog( InputAnalog.RightStickX );
			float sy = Input.GetAnalog( InputAnalog.RightStickY );
			bool held = MathF.Abs( sx ) + MathF.Abs( sy ) > 0.15f;
			if ( held )
			{
				// Hold the stick to keep spinning round the bike, as far as you like.
				_orbitYaw -= sx * StickSpinSpeed * dt;
				_orbitPitch = (_orbitPitch + sy * StickSpinSpeed * 0.5f * dt).Clamp( OrbitPitchRange.x, OrbitPitchRange.y );
			}
			else
			{
				// Let go: snap back behind the bike.
				float k = 1f - MathF.Exp( -StickReturnSpeed * dt );
				_orbitYaw = _orbitYaw.LerpDegreesTo( 0f, k );
				_orbitPitch = MathX.Lerp( _orbitPitch, 0f, k );
			}
			steering = held || MathF.Abs( MathX.DeltaDegrees( 0f, _orbitYaw ) ) > 1f;
		}
		else
		{
			if ( MathF.Abs( look.yaw ) > 0.01f || MathF.Abs( look.pitch ) > 0.01f )
			{
				_orbitYaw += look.yaw * OrbitSpeed;
				_orbitPitch = (_orbitPitch + look.pitch * OrbitSpeed).Clamp( OrbitPitchRange.x, OrbitPitchRange.y );
				_sinceOrbitInput = 0;
				steering = true;
			}
			else if ( _sinceOrbitInput > OrbitReturnDelay )
			{
				float k = 1f - MathF.Exp( -OrbitReturnSpeed * dt );
				_orbitYaw = _orbitYaw.LerpDegreesTo( 0f, k );
				_orbitPitch = MathX.Lerp( _orbitPitch, 0f, k );
			}
		}
		_orbitYaw = MathX.DeltaDegrees( 0f, _orbitYaw ); // keep within -180..180

		bool lookBack = Input.Down( "LookBack" );
		bool snap = lookBack != _wasLookingBack;
		_wasLookingBack = lookBack;

		var behind = Rotation.FromYaw( _yaw + _orbitYaw + (lookBack ? 180f : 0f) );
		// Speed feel kicks in over the top half of the speed range.
		float rush = ((Target.SpeedFraction - 0.4f) / 0.6f).Clamp( 0f, 1f );
		float height = Height * MathX.Lerp( 1f, FastHeightFactor, rush );
		// Smooth the camera's offset from the bike (not its world position), so it stays
		// the same distance behind no matter how fast you go. Height is smoothed separately
		// so jumps and bumps don't jerk the view.
		// Tilting up raises the camera along an arc over the bike.
		float tilt = _orbitPitch.DegreeToRadian();
		var targetOffset = -behind.Forward * Distance * MathF.Cos( tilt ) + Vector3.Up * (height + Distance * MathF.Sin( tilt ));
		// Orbiting follows the stick directly; looking back cuts straight to the rear view.
		float follow = snap ? 1f : steering ? 1f - MathF.Exp( -30f * dt ) : 1f - MathF.Exp( -FollowSharpness * 2f * dt );
		_offset = Vector3.Lerp( _offset, targetOffset, follow );
		_bikeZ = MathX.Lerp( _bikeZ, bikePos.z, 1f - MathF.Exp( -10f * dt ) );
		var desired = bikePos.WithZ( _bikeZ ) + _offset;

		// Don't let walls get between the camera and the bike.
		var pivot = bikePos + Vector3.Up * 50f;
		var tr = Scene.Trace.Ray( pivot, desired )
			.IgnoreGameObjectHierarchy( Target.GameObject )
			.WithoutTags( "prop" )
			.Radius( 8f )
			.Run();
		if ( tr.Hit ) desired = tr.EndPosition;

		if ( Target.IsCrashed )
			WorldPosition = Vector3.Lerp( WorldPosition, desired, 1f - MathF.Exp( -2f * dt ) ); // drift slowly to watch the wreck
		else
			WorldPosition = desired;

		bool orbiting = MathF.Abs( _orbitYaw ) > 20f || lookBack;
		var lookAt = bikePos + Vector3.Up * 40f + behind.Forward * (Target.IsCrashed || orbiting ? 0f : LookAhead);
		WorldRotation = Rotation.LookAt( (lookAt - WorldPosition).Normal, Vector3.Up );

		// A little rattle at high speed (only while on the ground and riding).
		if ( SpeedShake > 0 && rush > 0 && Target.IsGrounded && !Target.IsCrashed )
		{
			float t = Time.Now * 23f;
			float amount = SpeedShake * rush * rush;
			var shake = WorldRotation.Right * (MathF.Sin( t ) + MathF.Sin( t * 1.7f )) * 0.5f
				+ WorldRotation.Up * (MathF.Sin( t * 1.3f + 1f ) + MathF.Sin( t * 2.3f )) * 0.5f;
			_shakeOffset = shake * amount;
			WorldPosition += _shakeOffset;
		}

		if ( _camera.IsValid() )
		{
			float fov = MathX.Lerp( BaseFov, FastFov, Target.SpeedFraction );
			_camera.FieldOfView = MathX.Lerp( _camera.FieldOfView, fov, 1f - MathF.Exp( -4f * dt ) );
		}
	}

	private void ShowroomView()
	{
		// Right stick spins round the rider; the mouse wheel zooms.
		if ( Input.UsingController )
		{
			float dt = Time.Delta;
			GarageOrbit( Input.GetAnalog( InputAnalog.RightStickX ) * 150f * dt, -Input.GetAnalog( InputAnalog.RightStickY ) * 80f * dt );
		}
		float baseDist = GarageCameraOffset.WithZ( 0 ).Length;
		_garageZoom = _garageZoom.Clamp( GarageZoomRange.x / baseDist, GarageZoomRange.y / baseDist );

		var bike = Rotation.FromYaw( Target.Yaw );
		var focus = Target.WorldPosition + Vector3.Up * 42f;
		var o = GarageCameraOffset;
		float baseYaw = MathF.Atan2( o.y, o.x ).RadianToDegree();
		float dist = baseDist * _garageZoom;
		float pitch = (MathF.Atan2( o.z - 42f, baseDist ).RadianToDegree() + _garagePitch).Clamp( -15f, 75f );
		var around = Rotation.FromYaw( Target.Yaw + baseYaw + _garageYaw );
		var flat = around.Forward * dist * MathF.Cos( pitch.DegreeToRadian() );
		WorldPosition = focus + flat + Vector3.Up * dist * MathF.Sin( pitch.DegreeToRadian() );

		var look = Rotation.LookAt( (focus - WorldPosition).Normal, Vector3.Up );
		// Aim a little to the left of the rider so they sit on the right, beside the menu.
		WorldRotation = Rotation.LookAt( (focus + look.Left * GarageFrameShift * _garageZoom - WorldPosition).Normal, Vector3.Up );
		_shakeOffset = Vector3.Zero;
		if ( _camera.IsValid() ) _camera.FieldOfView = GarageFov;
	}
}
