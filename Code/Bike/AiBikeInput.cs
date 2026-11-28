using BashBlvd.Race;

namespace BashBlvd.Bike;

/// <summary>
/// A computer rider. Like <see cref="PlayerBikeInput"/>, it only decides what to press;
/// the bike itself is ridden by <see cref="BikeController"/>.
/// It follows the road in its own lane, eases off for bends, steers round bikes ahead,
/// and stays near the player (rubber-banding) so there's always someone to fight.
/// </summary>
[Title( "AI Bike Input" ), Category( "Bash Blvd/Bike" ), Icon( "smart_toy" )]
public sealed class AiBikeInput : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	/// <summary>Fraction of top speed this rider holds on straights when racing normally.</summary>
	[Property, Range( 0.6f, 1f )] public float Skill { get; set; } = 0.93f;

	/// <summary>Preferred lane: sideways distance from the centre line (+ is left).</summary>
	[Property] public float LaneOffset { get; set; } = 0f;

	/// <summary>When this far behind the player, ride flat out to catch up.</summary>
	[Property, Group( "Rubber Band" )] public float CatchUpGap { get; set; } = 2500f;

	/// <summary>When this far ahead of the player, ease off and let them catch up.</summary>
	[Property, Group( "Rubber Band" )] public float WaitGap { get; set; } = 3000f;

	[Property, Group( "Rubber Band" ), Range( 0.4f, 1f )] public float WaitSpeed { get; set; } = 0.75f;

	/// <summary>How keen this rider is to throw punches. 1 = about 1.5 punch attempts per second while someone's alongside.</summary>
	[Property, Group( "Fighting" ), Range( 0f, 3f )] public float Aggression { get; set; } = 0.8f;

	/// <summary>How long someone has to stay alongside before this rider reacts.</summary>
	[Property, Group( "Fighting" )] public float ReactionTime { get; set; } = 0.35f;

	/// <summary>When close enough to punch, the chance of kicking instead.</summary>
	[Property, Group( "Fighting" ), Range( 0f, 1f )] public float KickChance { get; set; } = 0.35f;

	[RequireComponent] public BikeCombat Combat { get; set; }

	private RaceTrack _track;
	private float _alongsideTime;
	private RaceManager _race;
	private float _avoid;
	private float _stuckTime;

	protected override void OnStart()
	{
		_track = Scene.Get<RaceTrack>();
		_race = Scene.Get<RaceManager>();
	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy || !_track.IsValid() ) return;

		if ( Bike.Frozen || Bike.IsCrashed )
		{
			Bike.Input = BikeInput.None;
			_stuckTime = 0;
			return;
		}

		// Done racing: pull up.
		if ( _race.IsValid() && _race.HasFinished( Bike ) )
		{
			Bike.Input = new BikeInput { Brake = 1f };
			return;
		}

		float dt = Time.Delta;
		var pos = Bike.WorldPosition;
		var (dist, side) = _track.Locate( pos );
		float speed = Bike.ForwardSpeed;

		// --- Steer round bikes just ahead in our lane ---
		float wantAvoid = 0f;
		foreach ( var other in Scene.GetAllComponents<BikeController>() )
		{
			if ( other == Bike || other.IsCrashed ) continue;
			var (oDist, oSide) = _track.Locate( other.WorldPosition );
			float ahead = oDist - dist;
			if ( ahead < 0f || ahead > 900f ) continue;
			float sideGap = side - oSide;
			if ( MathF.Abs( sideGap ) > 140f ) continue;
			// Go round on whichever side we're already leaning toward.
			wantAvoid = (sideGap >= 0f ? 1f : -1f) * 240f;
			break;
		}
		// ...and round cars on the road ahead (moving the opposite way counts double: they close fast).
		if ( wantAvoid == 0f )
		{
			foreach ( var car in Scene.GetAllComponents<TrafficCar>() )
			{
				if ( car.Route != TrafficRoute.AlongRoad ) continue;
				var (cDist, cSide) = _track.Locate( car.WorldPosition );
				float ahead = cDist - dist;
				float lookFor = car.Oncoming ? 2600f : 1400f;
				if ( ahead < 0f || ahead > lookFor ) continue;
				float sideGap = side - cSide;
				if ( MathF.Abs( sideGap ) > 230f ) continue;
				wantAvoid = (sideGap >= 0f ? 1f : -1f) * 320f;
				break;
			}
		}
		_avoid = MathX.Lerp( _avoid, wantAvoid, 1f - MathF.Exp( -3f * dt ) );

		// --- Pull alongside a nearby rider to get within arm's reach ---
		float closeIn = float.NaN;
		BikeController closeTarget = null;
		float closeAlong = 0f;
		if ( Aggression > 0f && Combat.CanAttack )
		{
			float best = float.MaxValue;
			foreach ( var other in Scene.GetAllComponents<BikeController>() )
			{
				if ( other == Bike || other.IsCrashed ) continue;
				var (oDist, oSide) = _track.Locate( other.WorldPosition );
				float along = oDist - dist;
				float across = oSide - side;
				if ( MathF.Abs( along ) > 250f || MathF.Abs( across ) > 320f ) continue;
				float score = MathF.Abs( along ) + MathF.Abs( across );
				if ( score >= best ) continue;
				best = score;
				// Sit about 60 units to whichever side of them we're already on.
				closeIn = oSide + (across >= 0f ? -60f : 60f);
				closeTarget = other;
				closeAlong = along;
			}
		}

		float edge = _track.RoadWidth * 0.5f - 80f;
		float wantSide = (float.IsNaN( closeIn ) ? LaneOffset + _avoid : closeIn).Clamp( -edge, edge );

		// --- Steering: aim at a point down the road ---
		float lookAhead = 700f + MathF.Abs( speed ) * 0.4f;
		var target = _track.GetPointAt( dist + lookAhead, wantSide );
		var to = (target - pos).WithZ( 0 );
		float wantYaw = Rotation.LookAt( to.Normal ).Yaw();
		float steer = (MathX.DeltaDegrees( Bike.Yaw, wantYaw ) / 20f).Clamp( -1f, 1f );

		// --- Speed: ease off for sharp bends ---
		var (_, yawNear) = _track.GetPointAt( dist + 300f );
		var (_, yawFar) = _track.GetPointAt( dist + 2200f );
		float bend = MathF.Abs( MathX.DeltaDegrees( yawNear, yawFar ) );
		float cornerFactor = bend > 25f ? MathX.Lerp( 1f, 0.7f, ((bend - 25f) / 50f).Clamp( 0f, 1f ) ) : 1f;

		// --- Rubber band around the player ---
		float paceFactor = Skill;
		if ( _race.IsValid() && _race.LeadHuman is { } player && player.Bike != Bike )
		{
			float gap = dist - player.Distance;
			if ( gap > WaitGap ) paceFactor = WaitSpeed;
			else if ( gap < -CatchUpGap ) paceFactor = 1f;
		}

		float targetSpeed = Bike.MaxSpeed * MathF.Min( paceFactor, cornerFactor );

		// Pulling alongside someone: match their speed, nudging forward or back to draw level.
		// (Only once they're moving, and never below a cruising pace, or riders side by side on the
		// start line would all wait for each other forever.)
		if ( closeTarget is not null && closeTarget.ForwardSpeed > 400f )
			targetSpeed = (closeTarget.ForwardSpeed + (closeAlong * 1.5f).Clamp( -300f, 300f )).Clamp( Bike.MaxSpeed * 0.35f, Bike.MaxSpeed * cornerFactor );
		float throttle = speed < targetSpeed - 30f ? 1f : 0f;
		float brake = speed > targetSpeed + 250f ? 0.5f : 0f;

		// --- Unstick: if we've been crawling for a while, ask to be put back on the road ---
		bool respawn = false;
		if ( speed < 150f ) _stuckTime += dt; else _stuckTime = 0f;
		if ( _stuckTime > 3f )
		{
			respawn = true;
			_stuckTime = 0f;
		}

		// --- Fighting: punch or kick anyone alongside (after a short reaction delay) ---
		bool punchLeft = false, punchRight = false, kickLeft = false, kickRight = false;
		var punchL = Combat.FindTarget( 1, AttackType.Punch );
		var punchR = Combat.FindTarget( -1, AttackType.Punch );
		var kickL = Combat.FindTarget( 1, AttackType.Kick );
		var kickR = Combat.FindTarget( -1, AttackType.Kick );
		if ( kickL is not null || kickR is not null )
		{
			_alongsideTime += dt;
			if ( _alongsideTime > ReactionTime && Combat.CanAttack && Game.Random.Float() < Aggression * 1.5f * dt )
			{
				// Close enough to punch? Mix punches and kicks. Only within kick range? Kick.
				bool inPunchRange = punchL is not null || punchR is not null;
				bool kick = !inPunchRange || Game.Random.Float() < KickChance;
				int hitSide = kick ? (kickL is not null ? 1 : -1) : (punchL is not null ? 1 : -1);
				if ( kick ) { kickLeft = hitSide == 1; kickRight = hitSide == -1; }
				else { punchLeft = hitSide == 1; punchRight = hitSide == -1; }
			}
		}
		else
		{
			_alongsideTime = 0f;
		}

		var held = Bike.Input;
		Bike.Input = new BikeInput
		{
			Throttle = throttle,
			Brake = brake,
			Steer = steer,
			Respawn = respawn,
			// Latch until BikeCombat reads them, in case it runs before us this tick.
			PunchLeft = punchLeft || held.PunchLeft,
			PunchRight = punchRight || held.PunchRight,
			KickLeft = kickLeft || held.KickLeft,
			KickRight = kickRight || held.KickRight,
		};
	}
}
