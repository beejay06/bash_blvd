namespace BashBlvd.Bike;

/// <summary>
/// Reads the local keyboard / gamepad and hands it to the bike on the same object.
/// This is the only bike script that knows about the player's controls.
///
/// Keyboard: W throttle, S front brake/reverse, Shift rear brake, A/D steer, Space wheelie / nose up, Ctrl nose down, Q/E punch left/right, Z/C kick left/right, R reset bike.
/// Gamepad: right trigger throttle, left trigger front brake/reverse, A rear brake, left stick steer, stick back wheelie / nose up, stick forward nose down, LB/RB punch left/right, X/B kick left/right, Y reset bike.
/// </summary>
[Title( "Player Bike Input" ), Category( "Bash Blvd/Bike" ), Icon( "sports_esports" )]
public sealed class PlayerBikeInput : Component
{
	[RequireComponent] public BikeController Bike { get; set; }
	[RequireComponent] public BikeCombat Combat { get; set; }

	/// <summary>Stick movement smaller than this is ignored, so a worn stick doesn't drift.</summary>
	[Property, Range( 0, 0.5f )] public float StickDeadzone { get; set; } = 0.12f;

	/// <summary>Stick response for wheelies: below 1 = a small pull lifts more (more sensitive), 1 = straight.</summary>
	[Property, Range( 0.3f, 1f )] public float WheelieResponse { get; set; } = 0.55f;

	protected override void OnUpdate()
	{
		// Later, for multiplayer: only the owning client reads its own controls.
		if ( IsProxy ) return;

		var move = Input.AnalogMove; // x = forward/back (W/S, left stick), y = left/right (A/D, left stick)

		float throttle, brake, rearBrake, wheelie, noseDown;
		if ( Input.UsingController )
		{
			// Gamepad: triggers for gas and brake, pull the stick back for a wheelie.
			// Gas is the right trigger only: pushing the stick up is now "nose down".
			throttle = Input.GetAnalog( InputAnalog.RightTrigger );
			noseDown = move.x > StickDeadzone ? (move.x - StickDeadzone) / (1f - StickDeadzone) : 0f;
			brake = Input.GetAnalog( InputAnalog.LeftTrigger );   // front brake
			rearBrake = Input.Down( "Jump" ) ? 1f : 0f;           // A button: rear brake
			float pull = -move.x > StickDeadzone ? (-move.x - StickDeadzone) / (1f - StickDeadzone) : 0f;
			// A small pull already does a lot; the last bit of travel adds less. Easier to feather.
			wheelie = MathF.Pow( pull.Clamp( 0f, 1f ), WheelieResponse );
		}
		else
		{
			// Keyboard: W gas, S brake, hold Space for a wheelie.
			throttle = Input.Down( "Forward" ) ? 1f : 0f;
			brake = Input.Down( "Backward" ) ? 1f : 0f;   // S: front brake
			rearBrake = Input.Down( "Run" ) ? 1f : 0f;    // Shift: rear brake
			wheelie = Input.Down( "Jump" ) ? 1f : 0f;
			noseDown = Input.Down( "Duck" ) ? 1f : 0f;
		}
		float steer = MathF.Abs( move.y ) < StickDeadzone ? 0f : move.y;

		var input = new BikeInput
		{
			Throttle = throttle.Clamp( 0f, 1f ),
			Brake = brake.Clamp( 0f, 1f ),
			RearBrake = rearBrake.Clamp( 0f, 1f ),
			Steer = steer.Clamp( -1f, 1f ),
			Wheelie = wheelie.Clamp( 0f, 1f ),
			NoseDown = noseDown.Clamp( 0f, 1f ),
			// Pressed is only true for one frame; keep it latched until the bike's physics tick reads it.
			Respawn = Bike.Input.Respawn || Input.Pressed( "Respawn" ),
			PunchLeft = Bike.Input.PunchLeft || Input.Pressed( "PunchLeft" ),
			PunchRight = Bike.Input.PunchRight || Input.Pressed( "PunchRight" ),
			KickLeft = Bike.Input.KickLeft || Input.Pressed( "KickLeft" ),
			KickRight = Bike.Input.KickRight || Input.Pressed( "KickRight" ),
		};

		Bike.Input = input;
	}
}
