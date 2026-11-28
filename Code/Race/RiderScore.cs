using BashBlvd.Bike;

namespace BashBlvd.Race;

/// <summary>
/// A rider's trick-and-fight score for the current race.
/// Points for wheelies that land (longer = more) and for punches and kicks that connect,
/// with a bonus for knocking someone off.
/// </summary>
[Title( "Rider Score" ), Category( "Bash Blvd/Race" ), Icon( "stars" )]
public sealed class RiderScore : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	[Property, Group( "Points" )] public int PunchPoints { get; set; } = 50;
	[Property, Group( "Points" )] public int KickPoints { get; set; } = 75;
	[Property, Group( "Points" )] public int KnockoutBonus { get; set; } = 250;
	/// <summary>Points per second of wheelie; long wheelies are worth more per second.</summary>
	[Property, Group( "Points" )] public int WheeliePointsPerSecond { get; set; } = 100;

	/// <summary>Synced so everyone can see each rider's score.</summary>
	[Sync] public int Points { get; set; }

	/// <summary>Race time when this rider crossed the finish line, or -1 if still racing. Set by the bike's owner.</summary>
	[Sync] public float FinishTime { get; set; } = -1f;

	/// <summary>The most recent award, for the HUD pop-up.</summary>
	public int LastAward { get; private set; }
	public string LastLabel { get; private set; }
	public TimeSince SinceLastAward { get; private set; } = 999f;

	protected override void OnEnabled()
	{
		Bike.OnWheelieLanded += WheelieLanded;
		BikeCombat.OnHitLanded += HitLanded;
	}

	protected override void OnDisabled()
	{
		Bike.OnWheelieLanded -= WheelieLanded;
		BikeCombat.OnHitLanded -= HitLanded;
	}

	public void Reset()
	{
		if ( !IsProxy )
		{
			Points = 0;
			FinishTime = -1f;
		}
		LastAward = 0;
		LastLabel = null;
		SinceLastAward = 999f;
	}

	private void WheelieLanded( BikeController bike, float seconds )
	{
		// e.g. 1 s = 100, 3 s ≈ 420, 5 s ≈ 810
		int pts = (int)(WheeliePointsPerSecond * MathF.Pow( seconds, 1.3f ));
		Award( pts, $"WHEELIE {seconds:F1}s" );
	}

	private void HitLanded( BikeController attacker, BikeController victim, AttackType type, bool knockedOut )
	{
		// Only the attacker's own game adds the points (then they sync to everyone).
		if ( attacker != Bike || IsProxy ) return;
		int pts = type == AttackType.Kick ? KickPoints : PunchPoints;
		string label = type == AttackType.Kick ? "KICK" : "PUNCH";
		if ( knockedOut )
		{
			pts += KnockoutBonus;
			label = "KNOCKOUT";
		}
		Award( pts, label );
	}

	private void Award( int pts, string label )
	{
		if ( pts <= 0 || IsProxy ) return;
		Points += pts;
		LastAward = pts;
		LastLabel = label;
		SinceLastAward = 0;
	}
}
