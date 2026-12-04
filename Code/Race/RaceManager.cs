using BashBlvd.Bike;

namespace BashBlvd.Race;

public enum RaceState
{
	/// <summary>Before the countdown: players pick their rider and vehicle, then press Ready.</summary>
	Garage,
	Countdown,
	Racing,
	Finished,
}

/// <summary>One rider in the race and how they're doing.</summary>
public sealed class RaceEntry
{
	public BikeController Bike { get; init; }
	public string Name { get; init; }
	/// <summary>A human player (this PC's or someone else's).</summary>
	public bool IsHuman { get; init; }
	/// <summary>The player sitting at this PC.</summary>
	public bool IsPlayer { get; init; }

	/// <summary>How far along the course, in inches.</summary>
	public float Distance { get; set; }

	/// <summary>Race time when they crossed the finish, or null if still racing.</summary>
	public float? FinishTime { get; set; }

	/// <summary>1 = leading.</summary>
	public int Place { get; set; }
}

/// <summary>
/// Runs one point-to-point race: starting grid, countdown, timer, positions, finish order,
/// best time and quick restart. Every bike in the scene takes part.
///
/// Multiplayer: the host runs the countdown and race clock and everyone sees the same values.
/// Each player's game looks after its own bike (lining up on the grid, recording its finish time),
/// and the host does the same for the computer riders. Anyone can ask the host to restart.
/// </summary>
[Title( "Race Manager" ), Category( "Bash Blvd/Race" ), Icon( "flag" )]
public sealed class RaceManager : Component
{
	[Property] public RaceTrack Track { get; set; }
	[Property] public float CountdownSeconds { get; set; } = 3f;

	[Property, Group( "Grid" )] public float GridRowSpacing { get; set; } = 280f;
	[Property, Group( "Grid" )] public float GridLaneOffset { get; set; } = 160f;

	// --- Shared race state, run by the host ---
	[Sync( SyncFlags.FromHost )] public RaceState State { get; set; } = RaceState.Garage;

	/// <summary>Skip the garage screen and go straight to the countdown (handy for quick testing).</summary>
	[Property] public bool SkipGarage { get; set; }
	/// <summary>Seconds since GO (the shared race clock).</summary>
	[Sync( SyncFlags.FromHost )] public float Clock { get; set; }
	[Sync( SyncFlags.FromHost )] public float CountdownLeft { get; set; }
	/// <summary>Seconds since the current state started (used for the "GO!" flash).</summary>
	[Sync( SyncFlags.FromHost )] public float TimeInState { get; set; }

	/// <summary>The bike ridden by the player at this PC (null until it has spawned).</summary>
	public BikeController PlayerBike => _localBike.IsValid() && !_localBike.IsProxy ? _localBike : (_localBike = FindLocalBike());

	/// <summary>This player's race time: counts from GO, freezes when they finish.</summary>
	public float RaceTime => LocalFinishTime ?? Clock;
	public float? LocalFinishTime => ScoreOf( PlayerBike ) is { FinishTime: >= 0f } s ? s.FinishTime : null;
	public bool LocalFinished => LocalFinishTime is not null;

	public float? BestTime { get; private set; }
	public bool LastWasBest { get; private set; }

	/// <summary>0 at the start line, 1 at the finish.</summary>
	public float PlayerProgress => PlayerEntry is null ? 0f : ProgressOf( PlayerEntry.Distance );

	public IReadOnlyList<RaceEntry> Standings => _standings;
	public RaceEntry PlayerEntry => _standings.FirstOrDefault( e => e.IsPlayer );
	public int RiderCount => _standings.Count;

	private readonly List<RaceEntry> _standings = new();
	private BikeController _localBike;
	private bool _wasLocalFinished;

	protected override void OnStart()
	{
		Track ??= Scene.Get<RaceTrack>();
		CourseSurfaces.Apply( Scene );
		if ( !IsProxy ) BeginRace();
	}

	/// <summary>Ask the host to restart the race for everyone.</summary>
	[Rpc.Host]
	public void RequestRestart()
	{
		BeginRace();
	}

	private void BeginRace()
	{
		State = SkipGarage ? RaceState.Countdown : RaceState.Garage;
		Clock = 0f;
		TimeInState = 0f;
		CountdownLeft = CountdownSeconds;
		LineUp();
	}

	/// <summary>On every player's game: put the bikes we control on the grid and reset their race.</summary>
	[Rpc.Broadcast]
	private void LineUp()
	{
		if ( !Track.IsValid() ) return;
		var bikes = GridOrder();
		for ( int i = 0; i < bikes.Count; i++ )
		{
			var bike = bikes[i];
			bike.Components.Get<RiderScore>()?.Reset();
			if ( bike.IsProxy ) continue;
			if ( bike.Components.Get<RiderLoadout>() is { } loadout ) loadout.Ready = false;
			var (pos, yaw) = GridSpot( i );
			bike.RespawnAt( pos, yaw );
			bike.Frozen = true;
		}
		LastWasBest = false;
		_wasLocalFinished = false;
	}

	/// <summary>Bikes in grid order. The same on every player's game: humans first, then by object id.</summary>
	public List<BikeController> GridOrder() => Scene.GetAllComponents<BikeController>()
		.OrderBy( b => IsHuman( b ) ? 0 : 1 )
		.ThenBy( b => b.GameObject.Id )
		.ToList();

	/// <summary>Where grid slot <paramref name="index"/> is (two bikes per row).</summary>
	public (Vector3 Position, float Yaw) GridSpot( int index )
	{
		int row = index / 2;
		float lane = (index % 2 == 0 ? 1f : -1f) * GridLaneOffset;
		float d = Track.StartDistance - 60f - row * GridRowSpacing;
		var (_, yaw) = Track.GetPointAt( d );
		return (Track.GetPointAt( d, lane ), yaw);
	}

	/// <summary>Every human rider has pressed Ready on the garage screen (computer riders are always ready).</summary>
	public bool EveryoneReady
	{
		get
		{
			var players = Scene.GetAllComponents<RiderLoadout>().ToList();
			return players.Count > 0 && players.All( l => l.Ready );
		}
	}

	/// <summary>Names of the human riders still picking (for the garage screen).</summary>
	public IEnumerable<string> NotReady => Scene.GetAllComponents<RiderLoadout>()
		.Where( l => !l.Ready )
		.Select( l => l.IsProxy && l.GameObject.Network.Owner is { } o ? o.DisplayName : "You" );

	public bool HasFinished( BikeController bike ) => ScoreOf( bike ) is { FinishTime: >= 0f };

	protected override void OnUpdate()
	{
		// Restart any time with the Restart button; on your finish screen, Jump (A / Space) also works.
		bool raceAgain = LocalFinished && Input.Pressed( "Jump" );
		if ( Input.Pressed( "Restart" ) || raceAgain ) RequestRestart();
	}

	protected override void OnFixedUpdate()
	{
		if ( !Track.IsValid() ) return;
		float dt = Time.Delta;

		// --- Host: run the clock ---
		if ( !IsProxy )
		{
			TimeInState += dt;
			if ( State == RaceState.Garage )
			{
				CountdownLeft = CountdownSeconds;
				// Everyone's picked and pressed Ready: start the countdown.
				if ( EveryoneReady )
				{
					State = RaceState.Countdown;
					TimeInState = 0f;
				}
			}
			else if ( State == RaceState.Countdown )
			{
				CountdownLeft = MathF.Max( 0f, CountdownSeconds - TimeInState );
				if ( CountdownLeft <= 0f )
				{
					State = RaceState.Racing;
					TimeInState = 0f;
				}
			}
			else
			{
				Clock += dt;
			}
		}

		// --- Every player's game: look after the bikes we control ---
		foreach ( var bike in Scene.GetAllComponents<BikeController>() )
		{
			if ( bike.IsProxy ) continue;
			bike.Frozen = State is RaceState.Garage or RaceState.Countdown;
			var score = ScoreOf( bike );
			if ( score is not null && score.FinishTime < 0f && State == RaceState.Racing )
			{
				float progress = ProgressOf( Track.Locate( bike.WorldPosition ).Distance );
				if ( progress >= 1f ) score.FinishTime = Clock;
			}
		}

		UpdateStandings();

		// Best time for the player at this PC.
		if ( LocalFinished && !_wasLocalFinished )
		{
			float t = LocalFinishTime.Value;
			LastWasBest = BestTime is null || t < BestTime;
			if ( LastWasBest ) BestTime = t;
		}
		_wasLocalFinished = LocalFinished;
	}

	private float ProgressOf( float distance ) => ((distance - Track.StartDistance) / Track.RaceLength).Clamp( 0f, 1f );

	private void UpdateStandings()
	{
		var local = PlayerBike;
		_standings.Clear();
		foreach ( var bike in Scene.GetAllComponents<BikeController>() )
		{
			var score = ScoreOf( bike );
			bool isPlayer = bike == local;
			var id = bike.Components.Get<RiderIdentity>();
			_standings.Add( new RaceEntry
			{
				Bike = bike,
				IsHuman = IsHuman( bike ),
				IsPlayer = isPlayer,
				// Human riders are named after their Steam account; computer riders use their identity.
				Name = isPlayer ? "YOU"
					: IsHuman( bike ) && bike.GameObject.Network.Owner is { } owner ? owner.DisplayName
					: id?.DisplayName ?? bike.GameObject.Name,
				Distance = Track.Locate( bike.WorldPosition ).Distance,
				FinishTime = score is { FinishTime: >= 0f } ? score.FinishTime : null,
			} );
		}
		_standings.Sort( ( a, b ) =>
		{
			if ( a.FinishTime is not null && b.FinishTime is not null ) return a.FinishTime.Value.CompareTo( b.FinishTime.Value );
			if ( a.FinishTime is not null ) return -1;
			if ( b.FinishTime is not null ) return 1;
			return b.Distance.CompareTo( a.Distance );
		} );
		for ( int i = 0; i < _standings.Count; i++ ) _standings[i].Place = i + 1;
	}

	/// <summary>The furthest-along human rider (computer riders pace themselves against them).</summary>
	public RaceEntry LeadHuman => _standings.Where( e => e.IsHuman ).OrderByDescending( e => e.Distance ).FirstOrDefault();

	private static bool IsHuman( BikeController bike ) => bike.Components.Get<PlayerBikeInput>( true ) is not null;
	private static RiderScore ScoreOf( BikeController bike ) => bike?.Components.Get<RiderScore>();

	private BikeController FindLocalBike() => Scene.GetAllComponents<PlayerBikeInput>()
		.Where( p => !p.IsProxy )
		.Select( p => p.Bike )
		.FirstOrDefault( b => b.IsValid() );

	/// <summary>Formats seconds as m:ss.cc, e.g. 1:07.42.</summary>
	public static string FormatTime( float seconds )
	{
		var t = TimeSpan.FromSeconds( MathF.Max( 0, seconds ) );
		return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}";
	}

	/// <summary>1 → "1st", 2 → "2nd", 11 → "11th".</summary>
	public static string Ordinal( int n )
	{
		if ( n % 100 is 11 or 12 or 13 ) return $"{n}th";
		return (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" };
	}
}
