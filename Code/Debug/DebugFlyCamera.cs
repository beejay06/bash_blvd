namespace BashBlvd.Debug;

/// <summary>
/// Free-flying spectator camera for looking around test scenes in play mode.
/// Put it on the same object as the CameraComponent.
/// Keyboard: WASD move, mouse look, Space up, Ctrl down, Shift fast.
/// Gamepad: left stick move, right stick look, A up, B down, left stick click fast.
/// Turn it off once a bike's follow camera takes over.
/// </summary>
[Title( "Debug Fly Camera" ), Category( "Bash Blvd/Debug" ), Icon( "videocam" )]
public sealed class DebugFlyCamera : Component
{
	[Property] public float Speed { get; set; } = 600f;
	[Property] public float FastMultiplier { get; set; } = 4f;

	private Angles _look;

	protected override void OnStart()
	{
		_look = WorldRotation.Angles();
	}

	protected override void OnUpdate()
	{
		_look += Input.AnalogLook;
		_look.pitch = _look.pitch.Clamp( -89f, 89f );
		_look.roll = 0f;
		WorldRotation = _look.ToRotation();

		var move = Input.AnalogMove;
		var dir = WorldRotation.Forward * move.x + WorldRotation.Left * move.y;
		if ( Input.Down( "Jump" ) ) dir += Vector3.Up;
		if ( Input.Down( "Duck" ) ) dir += Vector3.Down;

		var speed = Speed * (Input.Down( "Run" ) ? FastMultiplier : 1f);
		WorldPosition += dir.ClampLength( 1f ) * speed * Time.Delta;
	}
}
