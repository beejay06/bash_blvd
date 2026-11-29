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
	/// <summary>How far the shoulders twist into a punch, in degrees.</summary>
	public float PunchTwist { get; set; } = 8f;
	/// <summary>How far the grip sits from the wrist, along the hand (the bar lies across the palm, not at the wrist).</summary>
	public float PalmReach { get; set; } = 2.0f;
	/// <summary>How far the bar sits under the palm.</summary>
	public float PalmDepth { get; set; } = 0.4f;

	/// <summary>How tightly the hands close into a fist / around the grips, in degrees per finger joint.</summary>
	public float FistCurl { get; set; } = 75f;
	/// <summary>Which way round the knuckle line the fingers bend (+1 or -1, depending on the hand model).</summary>
	public float CurlSign { get; set; } = 1f;
	[Property, Group( "Attacks" )] public float KickLean { get; set; } = 8f;


	/// <summary>How far the rider jolts away when hit, in degrees.</summary>
	[Property, Group( "Hit Reaction" )] public float HitJolt { get; set; } = 30f;

	// Where the limb points at full extension, relative to the bike: (forward, outward, up).
	// Upper = shoulder→elbow or hip→knee; Lower = elbow→hand or knee→ankle.
	// Both thrust out-and-forward, so the hand / foot travels sideways toward the rider alongside
	// rather than swinging back from the bars.
	// A real punch, in three beats: pull the fist back by the chin (elbow cocked back and down),
	// snap the arm out straight at the rider alongside (shoulder height), then bring it back to the bars.
	private static readonly Vector3 ChamberUpper = new( -0.55f, 0.45f, -0.7f );
	private static readonly Vector3 ChamberLower = new( 0.55f, -0.2f, 0.85f );
	private static readonly Vector3 StrikeUpper = new( 0.3f, 1f, 0.05f );
	private static readonly Vector3 StrikeLower = new( 0.35f, 1f, 0.1f );
	private static readonly Vector3 KickUpper = new( 0.75f, 1f, -0.35f );
	private static readonly Vector3 KickLower = new( 0.55f, 1f, -0.55f );
	// Sitting low in the kart, a kick goes out flat at hip height instead of down at the road.
	private static readonly Vector3 KartKickUpper = new( 0.35f, 1f, 0.12f );
	private static readonly Vector3 KartKickLower = new( 0.45f, 1f, 0.02f );

	public SkinnedModelRenderer BodyRenderer { get; private set; }
	public CitizenAnimationHelper Animator { get; private set; }

	private GameObject _body;
	private GameObject _helmet;
	private Transform _helmetOnHead;
	private float _helmetScale = 1f;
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
	private float _punchT = -1f;   // how far through the current punch (0-1), or -1 when not punching

	/// <summary>A limb's bones: everything from the upper bone down, and everything from the middle joint down.</summary>
	private sealed class Limb
	{
		public BoneCollection.Bone Root, Mid, End;
		public List<BoneCollection.Bone> All, Lower;
		/// <summary>The bone the limb hangs from (collarbone / pelvis), which we never move ourselves.</summary>
		public BoneCollection.Bone Parent;
		/// <summary>The model's rest pose for the limb and its parent, in model space.</summary>
		public Dictionary<BoneCollection.Bone, Transform> Bind;
		public Transform ParentBind;
		/// <summary>Arms: each finger joint with everything below it (for making a fist).</summary>
		public List<(BoneCollection.Bone Joint, BoneCollection.Bone Next, List<BoneCollection.Bone> Below)> Fingers = new();
		public BoneCollection.Bone IndexBase, PinkyBase;
		/// <summary>Arms: the hand and everything below it (turned to sit on the grip).</summary>
		public List<BoneCollection.Bone> Hand = new();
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
		var bikeLook = Components.Get<BikeAppearance>( true );
		var seat = bikeLook?.SeatAdjust( look.Vehicle ) ?? Vector3.Zero;
		// Lean forward at the hips to reach the bars.
		var lean = Rotation.FromPitch( bikeLook?.SeatLean( look.Vehicle ) ?? 0f );

		_body = new GameObject( rider, true, "Body" );
		_body.Flags |= GameObjectFlags.NotSaved;
		// Lean around the hips. On the low kart seat the hips sit lower too, so the pivot moves with the seat.
		var hips = look.Vehicle == VehicleKind.GoKart ? HipPivot + seat : HipPivot;
		_body.LocalPosition = hips + lean * (BodyOffset + seat - hips);
		_body.LocalRotation = lean * Rotation.FromYaw( BodyYaw );
		_bodyRest = _body.LocalTransform;

		// The person: s&box's realistic human, as a man or woman, with the picked face and skin tone.
		bool female = look.Female;
		BodyRenderer = _body.Components.Create<SkinnedModelRenderer>();
		BodyRenderer.Model = Model.Load( RiderLook.HumanModel );
		if ( RiderLook.BodyMask( female ) is ulong mask ) BodyRenderer.BodyGroups = mask;
		BodyRenderer.SetBodyGroup( "Head", look.HeadChoice );
		BodyRenderer.MaterialGroup = look.SkinGroup;

		Animator = _body.Components.Create<CitizenAnimationHelper>();
		Animator.Target = BodyRenderer;
		Animator.IsSitting = true;
		Animator.Sitting = CitizenAnimationHelper.SittingStyle.Chair;
		Animator.IsGrounded = true;
		Animator.HoldType = CitizenAnimationHelper.HoldTypes.None;

		// Clothing: each piece is its own model that follows the body's skeleton.
		foreach ( var (item, colour) in RiderLook.ParseEntries( look.Outfit ) )
		{
			// A bike helmet covers the hair and any hat (the face and beard still show through the visor).
			if ( look.HelmetModel is not null && RiderLook.SlotOf( item ) is OutfitSlot.Hair or OutfitSlot.Headwear ) continue;
			var model = female && !string.IsNullOrEmpty( item.HumanAltFemaleModel ) ? item.HumanAltFemaleModel : item.HumanAltModel;
			if ( string.IsNullOrEmpty( model ) ) continue;
			var go = new GameObject( _body, true, item.Title ?? "Clothing" );
			go.Flags |= GameObjectFlags.NotSaved;
			var piece = go.Components.Create<SkinnedModelRenderer>();
			piece.Model = Model.Load( model );
			if ( !string.IsNullOrEmpty( item.MaterialGroup ) ) piece.MaterialGroup = item.MaterialGroup;
			if ( RiderLook.TintFor( item, colour ) is Color tint ) piece.Tint = tint;
			piece.BoneMergeTarget = BodyRenderer;
		}

		// Bike helmet: a separate model that follows the head bone (see OnPreRender).
		_helmet = null;
		if ( look.HelmetModel is { } helmetPath && Model.Load( helmetPath ) is { IsError: false } helmetModel
			&& BodyRenderer.Model.Bones.AllBones.FirstOrDefault( b => b.Name == "head" ) is { } headBone )
		{
			_helmet = new GameObject( _body, true, "Helmet" );
			_helmet.Flags |= GameObjectFlags.NotSaved;
			_helmet.Components.Create<ModelRenderer>().Model = helmetModel;
			// Upright and facing forward in the body's frame, just under the head bone; kept relative to the head.
			var headRest = headBone.LocalTransform;   // model-space rest pose
			var wanted = new Transform( headRest.Position + look.HelmetOffset, Rotation.Identity );
			_helmetScale = look.HelmetScale;
			_helmetOnHead = headRest.ToLocal( wanted );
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
		if ( limb.Root is null || limb.Mid is null || limb.End is null ) return null;
		limb.Parent = limb.Root.Parent;
		limb.ParentBind = limb.Parent?.LocalTransform ?? default;   // a bone's LocalTransform is its model-space rest pose
		limb.Bind = limb.All.ToDictionary( b => b, b => b.LocalTransform );

		// Fingers (arms only): index, middle, ring and pinky, three joints each.
		string s = root.EndsWith( "_L" ) ? "L" : "R";
		foreach ( var f in new[] { "index", "middle", "ring", "pinky" } )
		{
			for ( int k = 0; k < 3; k++ )
			{
				var joint = limb.All.FirstOrDefault( b => b.Name == $"finger_{f}_{k}_{s}" );
				if ( joint is null ) continue;
				var next = limb.All.FirstOrDefault( b => b.Name == $"finger_{f}_{k + 1}_{s}" );
				limb.Fingers.Add( (joint, next, limb.All.Where( b => Under( b, joint.Name ) ).ToList()) );
			}
		}
		limb.IndexBase = limb.All.FirstOrDefault( b => b.Name == $"finger_index_0_{s}" );
		limb.PinkyBase = limb.All.FirstOrDefault( b => b.Name == $"finger_pinky_0_{s}" );
		limb.Hand = limb.All.Where( b => Under( b, end ) ).ToList();
		return limb;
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

		bool punching = active && _attackType == AttackType.Punch;
		_punchT = punching ? t : -1f;

		// Small lean: into a punch, away from a kick. Pivot at the hips.
		float lean = _attackType == AttackType.Punch ? PunchLean * _attackSide : -KickLean * _attackSide;
		// Punch: the shoulders wind back, then whip round into the punch.
		float twist = punching ? PunchTwist * _attackSide * PunchBeat( t, -0.4f, 1f, 1f ) : 0f;
		if ( punching ) amount = PunchBeat( t, 0f, 1f, 1f );
		// Hit reaction: a sharp jolt away from the hit that wobbles and settles in about half a second.
		float jolt = 0f;
		if ( _sinceHit < 0.8f && !Bike.IsCrashed )
		{
			float ht = _sinceHit;
			jolt = HitJolt * _hitStrength * MathF.Exp( -6f * ht ) * MathF.Cos( 16f * ht ) * -_hitFrom;
		}

		var tilt = Rotation.FromRoll( -(lean * amount + jolt) ) * Rotation.FromPitch( -MathF.Abs( jolt ) * 0.4f ) * Rotation.FromYaw( twist );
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

		// Keep the helmet on the head as it moves.
		if ( _helmet.IsValid() && BodyRenderer.TryGetBoneTransform( "head", out var head ) )
			_helmet.WorldTransform = head.ToWorld( _helmetOnHead ).WithScale( _helmetScale );
		float amount = _poseAmount;
		bool punch = _attackType == AttackType.Punch;
		int attackArm = _attackSide >= 0 ? 0 : 1;

		// A kick just finished: let go of the leg (this also drops the arms, which are posed again below).
		bool kicking = amount > 0.001f && !punch;
		if ( _posing && !kicking )
		{
			BodyRenderer.ClearPhysicsBones();
			_posing = false;
		}

		var look = Components.Get<BikeAppearance>();
		// Hands on the handlebars. A punching arm swings from the grip out to the side and back.
		// Arms are built fresh from the rest pose every frame (hung off the collarbone), so they can't creep.
		for ( int i = 0; i < 2; i++ )
		{
			var arm = _arms[i];
			if ( arm is null || Bike.IsCrashed || ArmRestPose( arm ) is not { } rest ) continue;
			int side = i == 0 ? 1 : -1;
			Vector3 upper, lower;
			// The hand's frame on the grip (world space): fingers' direction, bar direction, palm facing the bar.
			Vector3? handDir = null, barAxis = null;
			float holding = 1f;
			if ( look is not null && look.GripFrame( side ) is { } frame )
			{
				var vis = Bike.Visual.WorldTransform;
				var d = vis.Rotation * frame.HandDir;
				var a = vis.Rotation * frame.BarAxis;
				a = (a - d * Vector3.Dot( a, d )).Normal;
				var palm = Vector3.Cross( a, d ).Normal;
				if ( Vector3.Dot( palm, vis.Rotation.Down ) < 0f && Vector3.Dot( palm, vis.Rotation.Left * side ) < 0.5f ) palm = -palm;
				handDir = d; barAxis = a;
				_gripTarget = vis.PointToWorld( frame.Point ) - d * PalmReach - palm * PalmDepth;
			}
			else _gripTarget = null;
			if ( !GripDirections( arm, rest, side, out upper, out lower ) )
			{
				// No bars to hold: arms hang down by the tank.
				upper = BikeDirection( new Vector3( 0.4f, 0.15f, -1f ), side );
				lower = BikeDirection( new Vector3( 1f, 0f, -0.3f ), side );
			}
			if ( punch && i == attackArm && _punchT >= 0f )
			{
				// Grip → fist pulled back → arm snaps out straight → back to the grip.
				float t = _punchT;
				var gu = upper; var gl = lower;
				var cu = BikeDirection( ChamberUpper, side ); var cl = BikeDirection( ChamberLower, side );
				var su = BikeDirection( StrikeUpper, side ); var sl = BikeDirection( StrikeLower, side );
				if ( t < 0.3f ) { float k = Smooth( t / 0.3f ); upper = Mix( gu, cu, k ); lower = Mix( gl, cl, k ); }
				else if ( t < 0.42f ) { float k = Smooth( (t - 0.3f) / 0.12f ); upper = Mix( cu, su, k ); lower = Mix( cl, sl, k ); }
				else if ( t < 0.7f ) { upper = su; lower = sl; }
				else { float k = Smooth( (t - 0.7f) / 0.3f ); upper = Mix( su, gu, k ); lower = Mix( sl, gl, k ); }
				holding = 1f - PunchBeat( t, 1f, 1f, 1f );   // let go of the bar while the fist is out
			}
			PoseLimb( arm, upper, lower, 1f, rest, handDir, barAxis, holding );
		}

		// Kart: legs stretch forward to the pedals (a kick swings the leg out flat from there).
		if ( look?.FootLocal( 1 ) is not null && !Bike.IsCrashed )
		{
			for ( int i = 0; i < 2; i++ )
			{
				var legLimb = _legs[i];
				if ( legLimb is null || ArmRestPose( legLimb ) is not { } rest ) continue;
				int side = i == 0 ? 1 : -1;
				var foot = Bike.Visual.WorldTransform.PointToWorld( look.FootLocal( side ).Value );
				var bike = Bike.Visual.WorldRotation;
				// Knees bend up and a little outward.
				var pole = bike.Up + bike.Forward * 0.4f + bike.Left * side * 0.35f;
				TwoBoneDirections( legLimb, rest, foot, pole, out var upper, out var lower );
				if ( kicking && i == attackArm )
				{
					upper = Mix( upper, BikeDirection( KartKickUpper, side ), amount );
					lower = Mix( lower, BikeDirection( KartKickLower, side ), amount );
				}
				PoseLimb( legLimb, upper, lower, 1f, rest );
			}
			return;
		}

		if ( kicking && _legs[attackArm] is { } leg )
		{
			PoseLimb( leg, BikeDirection( KickUpper, _attackSide ), BikeDirection( KickLower, _attackSide ), amount );
			_posing = true;
		}
	}

	/// <summary>
	/// Simple two-bone reach: which way the upper and lower part of a limb point so its end lands on
	/// <paramref name="target"/>, with the middle joint bending toward <paramref name="pole"/>.
	/// </summary>
	private void TwoBoneDirections( Limb limb, Dictionary<BoneCollection.Bone, Transform> rest, Vector3 target, Vector3 pole, out Vector3 upper, out Vector3 lower )
	{
		var root = BodyRenderer.WorldTransform.PointToWorld( rest[limb.Root].Position );
		float l1 = rest[limb.Root].Position.Distance( rest[limb.Mid].Position );
		float l2 = rest[limb.Mid].Position.Distance( rest[limb.End].Position );
		var to = target - root;
		float d = to.Length.Clamp( MathF.Abs( l1 - l2 ) + 0.5f, l1 + l2 - 0.2f );
		var dir = to.Normal;
		var perp = (pole - dir * Vector3.Dot( pole, dir )).Normal;
		float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
		float h = MathF.Sqrt( MathF.Max( 0f, l1 * l1 - a * a ) );
		var mid = root + dir * a + perp * h;
		upper = (mid - root).Normal;
		lower = (root + dir * d - mid).Normal;
	}

	/// <summary>
	/// Which way the upper arm and forearm point to put the hand on the grip (simple two-bone reach).
	/// The elbow bends out to the side and down, like holding motorbike bars.
	/// </summary>
	private bool GripDirections( Limb arm, Dictionary<BoneCollection.Bone, Transform> rest, int side, out Vector3 upper, out Vector3 lower )
	{
		upper = lower = default;
		var look = Components.Get<BikeAppearance>();
		if ( look is null || !Bike.Visual.IsValid() || look.GripLocal( side ) is not Vector3 gripLocal ) return false;
		var toWorld = BodyRenderer.WorldTransform;
		var shoulderPos = toWorld.PointToWorld( rest[arm.Root].Position );

		// Aim the wrist so the bar ends up across the palm.
		var target = _gripTarget ?? Bike.Visual.WorldTransform.PointToWorld( gripLocal );
		var shoulder = shoulderPos;
		float l1 = rest[arm.Root].Position.Distance( rest[arm.Mid].Position );
		float l2 = rest[arm.Mid].Position.Distance( rest[arm.End].Position );
		var toGrip = target - shoulder;
		float d = toGrip.Length.Clamp( MathF.Abs( l1 - l2 ) + 0.5f, l1 + l2 - 0.2f );
		var dir = toGrip.Normal;

		// Elbow: out to the side, down and a little back.
		var bike = Bike.Visual.WorldRotation;
		var pole = bike.Left * side * 0.8f + bike.Down * 1f + bike.Backward * 0.3f;
		var perp = (pole - dir * Vector3.Dot( pole, dir )).Normal;
		float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
		float h = MathF.Sqrt( MathF.Max( 0f, l1 * l1 - a * a ) );
		var elbow = shoulder + dir * a + perp * h;
		var hand = shoulder + dir * d;

		upper = (elbow - shoulder).Normal;
		lower = (hand - elbow).Normal;
		return true;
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
	private void PoseLimb( Limb limb, Vector3 upperWorld, Vector3 lowerWorld, float amount, Dictionary<BoneCollection.Bone, Transform> start = null,
		Vector3? handDirWorld = null, Vector3? barAxisWorld = null, float holding = 0f )
	{
		var r = BodyRenderer;
		var toModel = r.WorldRotation.Inverse;
		var upperWant = (toModel * upperWorld).Normal;
		var lowerWant = (toModel * lowerWorld).Normal;

		var pose = start ?? new Dictionary<BoneCollection.Bone, Transform>( limb.All.Count );
		if ( start is null )
		{
			foreach ( var b in limb.All )
			{
				r.TryGetBoneTransform( b.Name, out var world );
				pose[b] = r.WorldTransform.ToLocal( world );
			}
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

		// 3. Turn the hand onto the grip: fingers along handDir, index-to-pinky along the bar (pinky at the bar end).
		if ( holding > 0.001f && handDirWorld is Vector3 hd && barAxisWorld is Vector3 ba && limb.Hand.Count > 0 && limb.IndexBase is not null && limb.PinkyBase is not null )
		{
			var wrist = pose[limb.End].Position;
			var knuckles = (pose[limb.IndexBase].Position + pose[limb.PinkyBase].Position) * 0.5f;
			var curDir = (knuckles - wrist).Normal;
			var curAcross = pose[limb.PinkyBase].Position - pose[limb.IndexBase].Position;
			var wantDir = (toModel * hd).Normal;
			var wantAcross = toModel * ba;
			var turn = Rotation.Slerp( Rotation.Identity, Frame( wantDir, wantAcross ) * Frame( curDir, curAcross ).Inverse, holding );
			foreach ( var b in limb.Hand )
			{
				var p = pose[b];
				pose[b] = new Transform( wrist + turn * (p.Position - wrist), turn * p.Rotation, p.Scale );
			}
		}

		// Hands make a fist (it also wraps them round the grips).
		if ( limb.Fingers.Count > 0 ) CurlFingers( limb, pose, FistCurl );

		foreach ( var b in limb.All ) r.SetBoneTransform( b, pose[b] );
	}

	/// <summary>
	/// The limb in its rest pose, hung off wherever its parent bone (the collarbone) is right now, in model space.
	/// Built from the model's rest pose rather than last frame's result, so repeated posing can't drift.
	/// </summary>
	private Dictionary<BoneCollection.Bone, Transform> ArmRestPose( Limb limb )
	{
		if ( limb.Parent is null || !BodyRenderer.TryGetBoneTransform( limb.Parent.Name, out var parentWorld ) ) return null;
		var parent = BodyRenderer.WorldTransform.ToLocal( parentWorld );
		var turn = parent.Rotation * limb.ParentBind.Rotation.Inverse;
		var pose = new Dictionary<BoneCollection.Bone, Transform>( limb.All.Count );
		foreach ( var b in limb.All )
		{
			var bind = limb.Bind[b];
			pose[b] = new Transform( parent.Position + turn * (bind.Position - limb.ParentBind.Position), turn * bind.Rotation, bind.Scale );
		}
		return pose;
	}

	/// <summary>A rotation whose forward is <paramref name="forward"/> and whose left is <paramref name="across"/> (made square to it).</summary>
	private static Rotation Frame( Vector3 forward, Vector3 across )
	{
		var f = forward.Normal;
		var l = (across - f * Vector3.Dot( across, f )).Normal;
		return Rotation.LookAt( f, Vector3.Cross( f, l ) );
	}

	private Vector3? _gripTarget;

	private static float Smooth( float x ) { x = x.Clamp( 0f, 1f ); return x * x * (3f - 2f * x); }
	private static Vector3 Mix( Vector3 a, Vector3 b, float k ) => Vector3.Lerp( a, b, k ).Normal;

	/// <summary>
	/// A value that follows the punch's beats: <paramref name="wind"/> while the fist is pulled back,
	/// <paramref name="strike"/> as it lands (held), easing back to 0 as the arm returns.
	/// </summary>
	private static float PunchBeat( float t, float wind, float strike, float hold )
	{
		if ( t < 0.3f ) return wind * Smooth( t / 0.3f );
		if ( t < 0.42f ) return MathX.Lerp( wind, strike, Smooth( (t - 0.3f) / 0.12f ) );
		if ( t < 0.7f ) return strike * hold;
		return strike * hold * (1f - Smooth( (t - 0.7f) / 0.3f ));
	}

	/// <summary>Close the hand: bend each finger joint toward the palm.</summary>
	private void CurlFingers( Limb limb, Dictionary<BoneCollection.Bone, Transform> pose, float degrees )
	{
		if ( limb.Fingers.Count == 0 || limb.IndexBase is null || limb.PinkyBase is null ) return;
		// Across the knuckles, from the index finger to the pinky.
		var across = (pose[limb.PinkyBase].Position - pose[limb.IndexBase].Position).Normal;
		foreach ( var (joint, next, below) in limb.Fingers )
		{
			var pivot = pose[joint].Position;
			// Fingers bend about the knuckle line (index to pinky), i.e. around the bar they're holding.
			var bend = Rotation.FromAxis( across * CurlSign, degrees );
			foreach ( var b in below )
			{
				var p = pose[b];
				pose[b] = new Transform( pivot + bend * (p.Position - pivot), bend * p.Rotation, p.Scale );
			}
		}
	}

	private static Rotation FromTo( Vector3 a, Vector3 b )
	{
		var axis = Vector3.Cross( a, b );
		float d = Vector3.Dot( a, b ).Clamp( -1f, 1f );
		if ( axis.Length < 1e-4f ) return d > 0 ? Rotation.Identity : Rotation.FromAxis( Vector3.Up, 180f );
		return Rotation.FromAxis( axis.Normal, MathF.Acos( d ) * (180f / MathF.PI) );
	}
}
