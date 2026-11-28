namespace BashBlvd.Bike;

public enum AttackType
{
	Punch,
	Kick,
}

/// <summary>
/// Punching and kicking from the saddle. Shared by every bike: the player, computer riders and (later)
/// other players. It reads the attack requests in <see cref="BikeController.Input"/>, swings the rider's
/// arm or leg, and shoves whoever is riding alongside on that side into a wobble (see BikeController.Stagger).
/// </summary>
[Title( "Bike Combat" ), Category( "Bash Blvd/Bike" ), Icon( "sports_mma" )]
public sealed class BikeCombat : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	[Property, Group( "Punch" )] public float Reach { get; set; } = 90f;
	[Property, Group( "Punch" )] public float ForwardWindow { get; set; } = 70f;
	[Property, Group( "Punch" )] public float Cooldown { get; set; } = 0.6f;
	[Property, Group( "Punch" )] public float SwingTime { get; set; } = 0.4f;
	/// <summary>Sideways shove a punch gives the victim (inches/sec).</summary>
	[Property, Group( "Punch" )] public float KnockForce { get; set; } = 550f;
	/// <summary>How long a punched rider wobbles.</summary>
	[Property, Group( "Punch" )] public float PunchWobbleTime { get; set; } = 0.8f;

	/// <summary>Kicks reach further and shove harder, but take longer to recover from.</summary>
	[Property, Group( "Kick" )] public float KickReach { get; set; } = 110f;
	[Property, Group( "Kick" )] public float KickForwardWindow { get; set; } = 80f;
	[Property, Group( "Kick" )] public float KickCooldown { get; set; } = 1.0f;
	[Property, Group( "Kick" )] public float KickSwingTime { get; set; } = 0.5f;
	[Property, Group( "Kick" )] public float KickForce { get; set; } = 720f;
	[Property, Group( "Kick" )] public float KickWobbleTime { get; set; } = 1.1f;

	/// <summary>True when a punch or kick can be thrown (they share one recovery timer).</summary>
	public bool CanAttack => _sinceAttack > _currentCooldown && !Bike.IsCrashed && !Bike.Frozen && !Bike.IsStaggered;
	public bool CanPunch => CanAttack;

	public BikeController LastVictim { get; private set; }
	public TimeSince SinceLastHit { get; private set; } = 999f;

	/// <summary>Fired on every player's game when a hit lands: (attacker, victim, punch or kick, knocked them off).</summary>
	public static event Action<BikeController, BikeController, AttackType, bool> OnHitLanded;

	private TimeSince _sinceAttack = 999f;
	private float _currentCooldown;
	private int _swingSide; // +1 left, -1 right
	private AttackType _swingType;
	private GameObject _armL, _armR, _legs;
	private Transform _armLRest, _armRRest, _legsRest;

	protected override void OnStart()
	{
		var rider = Bike.Rider;
		if ( !rider.IsValid() ) return;
		GameObject Find( string n ) => rider.Children.FirstOrDefault( c => c.Name == n );

		_armL = Find( "Arm L" );
		_armR = Find( "Arm R" );
		_legs = Find( "Legs" );
		if ( _armL.IsValid() ) _armLRest = _armL.LocalTransform;
		if ( _armR.IsValid() ) _armRRest = _armR.LocalTransform;
		if ( _legs.IsValid() ) _legsRest = _legs.LocalTransform;

	}

	protected override void OnFixedUpdate()
	{
		if ( IsProxy ) return;

		var input = Bike.Input;
		if ( !input.PunchLeft && !input.PunchRight && !input.KickLeft && !input.KickRight ) return;

		// Consume the request either way, so one pressed during recovery doesn't fire later.
		Bike.Input = input with { PunchLeft = false, PunchRight = false, KickLeft = false, KickRight = false };
		if ( !CanAttack ) return;

		if ( input.KickLeft || input.KickRight ) Attack( AttackType.Kick, input.KickLeft ? 1 : -1 );
		else Attack( AttackType.Punch, input.PunchLeft ? 1 : -1 );
	}

	/// <summary>Punch or kick on one side: +1 = left, -1 = right. Returns the rider hit, if any.</summary>
	public BikeController Attack( AttackType type, int side )
	{
		_sinceAttack = 0;
		_currentCooldown = type == AttackType.Kick ? KickCooldown : Cooldown;
		PlaySwing( (int)type, side );

		var victim = FindTarget( side, type );
		if ( victim is null ) return null;

		// The victim's own game decides what the hit does (wobble or wipeout) and tells everyone.
		float force = type == AttackType.Kick ? KickForce : KnockForce;
		var push = Rotation.FromYaw( Bike.Yaw ).Left * side * force;
		victim.ReceiveHit( Bike.GameObject.Id, (int)type, push, type == AttackType.Kick ? KickWobbleTime : PunchWobbleTime );
		LastVictim = victim;
		SinceLastHit = 0;
		return victim;
	}

	/// <summary>Show the swing on every player's screen.</summary>
	[Rpc.Broadcast]
	private void PlaySwing( int type, int side )
	{
		var t = (AttackType)type;
		_sinceAttack = 0;
		_swingSide = side;
		_swingType = t;
		Components.Get<RiderAppearance>()?.PlayAttack( t, side, t == AttackType.Kick ? KickSwingTime : SwingTime );
	}

	/// <summary>Called by the victim's game once it has decided what a hit did; runs on every player's game.</summary>
	[Rpc.Broadcast]
	public void AnnounceHit( Guid attackerId, int type, bool knockedOut )
	{
		var attacker = Scene.Directory.FindByGuid( attackerId )?.Components.Get<BikeController>();

		// The victim flinches away from whoever hit them.
		if ( !knockedOut && attacker.IsValid() )
		{
			float fromLeft = Vector3.Dot( attacker.WorldPosition - Bike.WorldPosition, Rotation.FromYaw( Bike.Yaw ).Left );
			Components.Get<RiderAppearance>()?.PlayHitReaction( fromLeft >= 0f ? 1 : -1, (AttackType)type == AttackType.Kick );
		}

		OnHitLanded?.Invoke( attacker, Bike, (AttackType)type, knockedOut );
	}

	/// <summary>Kept for older callers: a punch on one side.</summary>
	public BikeController Punch( int side ) => Attack( AttackType.Punch, side );

	/// <summary>The closest rider within reach of that attack on that side (+1 left, -1 right), or null.</summary>
	public BikeController FindTarget( int side, AttackType type = AttackType.Punch )
	{
		float reach = type == AttackType.Kick ? KickReach : Reach;
		float window = type == AttackType.Kick ? KickForwardWindow : ForwardWindow;
		var toLocal = Rotation.FromYaw( Bike.Yaw ).Inverse;
		BikeController best = null;
		float bestDist = float.MaxValue;

		foreach ( var other in Scene.GetAllComponents<BikeController>() )
		{
			if ( other == Bike || other.IsCrashed || other.Frozen ) continue;
			var local = toLocal * (other.WorldPosition - Bike.WorldPosition);
			if ( MathF.Abs( local.x ) > window ) continue;
			if ( MathF.Abs( local.z ) > 80f ) continue;
			float sideways = local.y * side; // positive = on the side we're attacking
			if ( sideways < 20f || sideways > reach ) continue;
			float d = local.Length;
			if ( d < bestDist )
			{
				bestDist = d;
				best = other;
			}
		}
		return best;
	}

	protected override void OnUpdate()
	{
		float swingTime = _swingType == AttackType.Kick ? KickSwingTime : SwingTime;
		float t = _sinceAttack / swingTime;
		float swing = (_swingSide != 0 && t < 1f && !Bike.IsCrashed) ? MathF.Sin( t * MathF.PI ) : 0f;
		bool punching = _swingType == AttackType.Punch;

		PoseArm( _armL, _armLRest, punching && _swingSide == 1 ? swing : 0f, 1f );
		PoseArm( _armR, _armRRest, punching && _swingSide == -1 ? swing : 0f, -1f );
		PoseLegs( _legs, _legsRest, punching ? 0f : swing * _swingSide );

	}


	private static void PoseArm( GameObject arm, Transform rest, float amount, float side )
	{
		if ( !arm.IsValid() ) return;
		arm.LocalRotation = rest.Rotation * Rotation.FromYaw( 80f * side * amount );
		arm.LocalPosition = rest.Position + new Vector3( 0, 10f * side * amount, 4f * amount );
	}

	// amount: -1..1, sign = which side the leg shoots out
	private static void PoseLegs( GameObject legs, Transform rest, float amount )
	{
		if ( !legs.IsValid() ) return;
		legs.LocalRotation = rest.Rotation * Rotation.FromRoll( -35f * amount );
		legs.LocalPosition = rest.Position + new Vector3( 0, 22f * amount, -4f * MathF.Abs( amount ) );
	}
}
