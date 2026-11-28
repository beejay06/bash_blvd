namespace BashBlvd.Bike;

/// <summary>
/// Everything a rider can ask the bike to do this tick.
/// Filled in by whoever controls the bike (a local player, a computer rider,
/// or later a networked player) and read by <see cref="BikeController"/>.
/// Keeping this separate from the physics means AI and multiplayer can drive the same bike code.
/// </summary>
public struct BikeInput
{
	/// <summary>0 = off, 1 = full throttle.</summary>
	public float Throttle;

	/// <summary>Front brake: 0 = off, 1 = full. Strong stopping. Holding a brake while stopped reverses slowly.</summary>
	public float Brake;

	/// <summary>Rear brake: 0 = off, 1 = full. Weaker, and lets the back wheel slide so you can swing it round corners.</summary>
	public float RearBrake;

	/// <summary>-1 = full right, +1 = full left (matches the engine's +Y = left).</summary>
	public float Steer;

	/// <summary>0 = none, 1 = pulling back as hard as possible to lift the front wheel.</summary>
	public float Wheelie;

	/// <summary>0 = none, 1 = pushing forward as hard as possible to bring the nose down
	/// (out of a wheelie, or while in the air).</summary>
	public float NoseDown;

	/// <summary>True on the tick the rider asks to be put back on the road.</summary>
	public bool Respawn;

	/// <summary>Punch to the left / right this tick (handled by <see cref="BikeCombat"/>).</summary>
	public bool PunchLeft;
	public bool PunchRight;

	/// <summary>Kick to the left / right this tick.</summary>
	public bool KickLeft;
	public bool KickRight;

	public static BikeInput None => default;
}
