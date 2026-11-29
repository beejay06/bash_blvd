using Sandbox.Citizen;
using BashBlvd.Race;

namespace BashBlvd.Bike;

/// <summary>
/// Puts a proper character on the bike in place of the placeholder boxes: one of s&box's realistic
/// humans, seated, in the clothes picked on the garage screen (see <see cref="RiderLoadout"/>).
/// Rebuilds itself when the picks change. Punches and kicks move the character's real arm or leg:
/// the limb swings out to the side (Road Rash style), holds a beat, then comes back.
/// </summary>
[Title( "Rider Appearance" ), Category( "Bash Blvd/Bike" ), Icon( "accessibility_new" )]
public sealed class RiderAppearance : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	/// <summary>Where the character's origin sits, relative to the Rider object (the vehicle's seat adjustment is added on top).</summary>
	[Property, Group( "Fit" )] public Vector3 BodyOffset { get; set; } = new( -2f, 0f, -10.6f );

	/// <summary>Extra turn for the character model, in degrees (0 = facing the bike's front).</summary>
	[Property, Group( "Fit" )] public float BodyYaw { get; set; } = 0f;

	/// <summary>Point the body tilts around for attack moves (roughly the hips), relative to the Rider object.</summary>
	[Property, Group( "Fit" )] public Vector3 HipPivot { get; set; } = new( -5f, 0f, 6f );

	/// <summary>How far the body leans into a punch / away from a kick, in degrees.</summary>
	[Property, Group( "Attacks" )] public float PunchLean { get; set; } = 10f;
	[Property, Group( "Attacks" )] public float KickLean { get; set; } = 8f;

	/// <summary>How far the rider jolts away when hit, in degrees.</summary>
	[Property, Group( "Hit Reaction" )] public float HitJolt { get; set; } = 30f;

	// Where the limb points at full extension, relative to the bike: (forward, outward, up).
	// Upper = shoulder→elbow or hip→knee; Lower = elbow→hand or knee→ankle.
	// Both thrust out-and-forward, so the hand / foot travels sideways toward the rider alongside
	// rather than swinging back from the bars.
	private static readonly Vector3 PunchUpper = new( 0.75f, 1f, -0.35f );
	private static readonly Vector3 PunchLower = new( 0.95f, 1f, -0.2f );
	private static readonly Vector3 KickUpper = new( 0.75f, 1f, -0.35f );
	private static readonly Vector3 KickLower = new( 0.55f, 1f, -0.55f );

	public SkinnedModelRenderer BodyRenderer { get; private set; }
	public CitizenAnimationHelper Animator { get; private set; }

	private GameObject _body;
	private string _builtKey;
	private Transform _bodyRest;
	private AttackType _attackType;
	private int _attackSide;
	private float _attackTime;
	private TimeSince _sinceAttack = 999f;
	private bool _posing;
	private int _hitFrom;          // +1 hit from the left, -1 from the right
	private float _hitStrength;
	private TimeSince _sinceHit = 999f;
	private float _poseAmount;

	/// <summary>A limb's bones: everything from the upper bone down, and everything from the middle joint down.</summary>
	private sealed class Limb
	{
		public BoneCollection.Bone Root, Mid, End;
		public List<BoneCollection.Bone> All, Lower;
	}

	// [0] = left, [1] = right
	private readonly Limb[] _arms = new Limb[2];
	private readonly Limb[] _legs = new Limb[2];

	protected override void OnAwake() => Build();

	/// <summary>Build the character. Safe to call again: it rebuilds if a code reload threw the built parts away.</summary>
	private void Build()
	{
		var rider = Bike.Rider;
		if ( !rider.IsValid() || _body.IsValid() ) return;

		// Leftover body from before a code reload (we lost track of it): replace it.
		foreach ( var old in rider.Children.Where( c => c.Name == "Body" ).ToList() ) old.Destroy();

		// Hide the placeholder boxes (keep the objects so nothing else breaks).
		foreach ( var r in rider.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			if ( r is not SkinnedModelRenderer ) r.Enabled = false;

		var look = RiderLook.For( GameObject );
		_builtKey = LookKey( look );
		var seat = Components.Get<BikeAppearance>( true )?.SeatAdjust( look.Vehicle ) ?? Vector3.Zero;

		_body = new GameObject( rider, true, "Body" );
		_body.Flags |= GameObjectFlags.NotSaved;
		_body.LocalPosition = BodyOffset + seat;
		_body.LocalRotation = Rotation.FromYaw( BodyYaw );
		_bodyRest = _body.LocalTransform;

		// The person: s&box's realistic human with one of its body presets (face, skin, male/female).
		var person = RiderLook.PersonByName( look.Person );
		bool female = RiderLook.IsFemale( person );
		BodyRenderer = _body.Components.Create<SkinnedModelRenderer>();
		BodyRenderer.Model = Model.Load( RiderLook.HumanModel );
		if ( person is not null )
		{
			if ( !string.IsNullOrEmpty( person.BodyMaterialGroup ) ) BodyRenderer.MaterialGroup = person.BodyMaterialGroup;
			if ( person.BodyGroupMask is ulong mask ) BodyRenderer.BodyGroups = mask;
		}

		Animator = _body.Components.Create<CitizenAnimationHelper>();
		Animator.Target = BodyRenderer;
		Animator.IsSitting = true;
		Animator.Sitting = CitizenAnimationHelper.SittingStyle.Chair;
		Animator.IsGrounded = true;
		Animator.HoldType = CitizenAnimationHelper.HoldTypes.None;

		// Clothing: each piece is its own model that follows the body's skeleton.
		foreach ( var item in RiderLook.Parse( look.Outfit ) )
		{
			var model = female && !string.IsNullOrEmpty( item.HumanAltFemaleModel ) ? item.HumanAltFemaleModel : item.HumanAltModel;
			if ( string.IsNullOrEmpty( model ) ) continue;
			var go = new GameObject( _body, true, item.Title ?? "Clothing" );
			go.Flags |= GameObjectFlags.NotSaved;
			var piece = go.Components.Create<SkinnedModelRenderer>();
			piece.Model = Model.Load( model );
			if ( !string.IsNullOrEmpty( item.MaterialGroup ) ) piece.MaterialGroup = item.MaterialGroup;
			piece.BoneMergeTarget = BodyRenderer;
		}

		var bones = BodyRenderer.Model.Bones.AllBones.ToList();
		for ( int i = 0; i < 2; i++ )
		{
			string s = i == 0 ? "L" : "R";
			_arms[i] = MakeLimb( bones, $"arm_upper_{s}", $"arm_lower_{s}", $"hand_{s}" );
			_legs[i] = MakeLimb( bones, $"leg_upper_{s}", $"leg_lower_{s}", $"ankle_{s}" );
		}
	}

	private static Limb MakeLimb( List<BoneCollection.Bone> bones, string root, string mid, string end )
	{
		static bool Under( BoneCollection.Bone b, string name )
		{
			for ( var x = b; x is not null; x = x.Parent ) if ( x.Name == name ) return true;
			return false;
		}
		var limb = new Limb
		{
			Root = bones.FirstOrDefault( b => b.Name == root ),
			Mid = bones.FirstOrDefault( b => b.Name == mid ),
			End = bones.FirstOrDefault( b => b.Name == end ),
			All = bones.Where( b => Under( b, root ) ).ToList(),
			Lower = bones.Where( b => Under( b, mid ) ).ToList(),
		};
		return limb.Root is null || limb.Mid is null || limb.End is null ? null : limb;
	}

	/// <summary>Play an attack move. side: +1 left, -1 right.</summary>
	public void PlayAttack( AttackType type, int side, float duration )
	{
		// Let go of whatever limb was still posed from the last move.
		if ( _posing && BodyRenderer.IsValid() )
		{
			BodyRenderer.ClearPhysicsBones();
			_posing = false;
		}
		_attackType = type;
		_attackSide = side;
		_attackTime = MathF.Max( duration, 0.05f );
		_sinceAttack = 0;
	}

	/// <summary>Flinch away from a hit. from: +1 = hit from the left, -1 = from the right.</summary>
	public void PlayHitReaction( int from, bool kick )
	{
		_hitFrom = from;
		_hitStrength = kick ? 1.3f : 1f;
		_sinceHit = 0;
	}

	// What the body was built from: the person and clothes, plus the vehicle (it moves the seat).
	private static string LookKey( RiderLook look ) => $"{look.Key}|{look.Vehicle}";

	protected override void OnUpdate()
	{
		// New picks on the garage screen: build the rider again.
		if ( _body.IsValid() && LookKey( RiderLook.For( GameObject ) ) != _builtKey )
		{
			if ( _posing ) BodyRenderer.ClearPhysicsBones();
			_posing = false;
			_body.Destroy();
			_body = null;
		}
		if ( !_body.IsValid() )
		{
			Build();
			if ( !_body.IsValid() ) return;
		}

		float t = _sinceAttack / _attackTime;
		bool active = t < 1f && !Bike.IsCrashed;

		// The limb snaps out, holds a beat, then comes back.
		float amount = 0f;
		if ( active )
		{
			amount = t < 0.25f ? t / 0.25f : t < 0.7f ? 1f : (1f - t) / 0.3f;
			amount = amount.Clamp( 0f, 1f );
			amount = amount * amount * (3f - 2f * amount);
		}

		// Small lean: into a punch, away from a kick. Pivot at the hips.
		float lean = _attackType == AttackType.Punch ? PunchLean * _attackSide : -KickLean * _attackSide;
		// Hit reaction: a sharp jolt away from the hit that wobbles and settles in about half a second.
		float jolt = 0f;
		if ( _sinceHit < 0.8f && !Bike.IsCrashed )
		{
			float ht = _sinceHit;
			jolt = HitJolt * _hitStrength * MathF.Exp( -6f * ht ) * MathF.Cos( 16f * ht ) * -_hitFrom;
		}

		var tilt = Rotation.FromRoll( -(lean * amount + jolt) ) * Rotation.FromPitch( -MathF.Abs( jolt ) * 0.4f );
		_body.LocalRotation = tilt * _bodyRest.Rotation;
		_body.LocalPosition = HipPivot + tilt * (_bodyRest.Position - HipPivot) + new Vector3( 0, jolt * 0.25f, 0 );

		_poseAmount = amount;
	}

	/// <summary>
	/// The limb pose is applied right before the frame is drawn. Doing it earlier in the frame leaves
	/// the arm or leg a frame behind the moving bike, which stretches it at speed.
	/// </summary>
	protected override void OnPreRender()
	{
		if ( !_body.IsValid() ) return;
		float amount = _poseAmount;
		if ( amount > 0.001f )
		{
			int i = _attackSide >= 0 ? 0 : 1;
			bool punch = _attackType == AttackType.Punch;
			var limb = punch ? _arms[i] : _legs[i];
			if ( limb is not null )
			{
				var upper = punch ? PunchUpper : KickUpper;
				var lower = punch ? PunchLower : KickLower;
				PoseLimb( limb, BikeDirection( upper, _attackSide ), BikeDirection( lower, _attackSide ), amount );
				_posing = true;
			}
		}
		else if ( _posing )
		{
			BodyRenderer.ClearPhysicsBones();
			_posing = false;
		}
	}

	// (forward, outward, up) relative to the bike → a world direction. side: +1 left, -1 right.
	private Vector3 BikeDirection( Vector3 v, int side )
	{
		var bike = Rotation.FromYaw( Bike.Yaw );
		return (bike.Forward * v.x + bike.Left * v.y * side + Vector3.Up * v.z).Normal;
	}

	/// <summary>
	/// Rotate the limb so its upper part points along <paramref name="upperWorld"/> and its lower part along
	/// <paramref name="lowerWorld"/>, blended in by <paramref name="amount"/> from the animated pose.
	/// Done in the model's own space, every frame, on top of the normal animation.
	/// </summary>
	private void PoseLimb( Limb limb, Vector3 upperWorld, Vector3 lowerWorld, float amount )
	{
		var r = BodyRenderer;
		var toModel = r.WorldRotation.Inverse;
		var upperWant = (toModel * upperWorld).Normal;
		var lowerWant = (toModel * lowerWorld).Normal;

		var pose = new Dictionary<BoneCollection.Bone, Transform>( limb.All.Count );
		foreach ( var b in limb.All )
		{
			r.TryGetBoneTransform( b.Name, out var world );
			pose[b] = r.WorldTransform.ToLocal( world );
		}

		// 1. Swing the whole limb at the shoulder / hip.
		var rootPos = pose[limb.Root].Position;
		var swing = Rotation.Slerp( Rotation.Identity, FromTo( (pose[limb.Mid].Position - rootPos).Normal, upperWant ), amount );
		foreach ( var b in limb.All )
		{
			var p = pose[b];
			pose[b] = new Transform( rootPos + swing * (p.Position - rootPos), swing * p.Rotation, p.Scale );
		}

		// 2. Straighten the elbow / knee to point the forearm / shin.
		var midPos = pose[limb.Mid].Position;
		var bend = Rotation.Slerp( Rotation.Identity, FromTo( (pose[limb.End].Position - midPos).Normal, lowerWant ), amount );
		foreach ( var b in limb.Lower )
		{
			var p = pose[b];
			pose[b] = new Transform( midPos + bend * (p.Position - midPos), bend * p.Rotation, p.Scale );
		}

		foreach ( var b in limb.All ) r.SetBoneTransform( b, pose[b] );
	}

	private static Rotation FromTo( Vector3 a, Vector3 b )
	{
		var axis = Vector3.Cross( a, b );
		float d = Vector3.Dot( a, b ).Clamp( -1f, 1f );
		if ( axis.Length < 1e-4f ) return d > 0 ? Rotation.Identity : Rotation.FromAxis( Vector3.Up, 180f );
		return Rotation.FromAxis( axis.Normal, MathF.Acos( d ) * (180f / MathF.PI) );
	}
}
