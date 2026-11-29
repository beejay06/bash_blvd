using BashBlvd.Bike;
using Sandbox.Network;

namespace BashBlvd.Race;

/// <summary>
/// Multiplayer: starts an online session when the game starts (friends-only, so Steam friends can join)
/// and gives every player who joins - including the host - their own bike, with their Steam name,
/// a paint colour, and starting picks for the garage screen (person, outfit, vehicle). Runs on the host.
/// </summary>
[Title( "Player Spawner" ), Category( "Bash Blvd/Race" ), Icon( "group_add" )]
public sealed class PlayerSpawner : Component, Component.INetworkListener
{
	/// <summary>The bike every player gets (prefabs/player_bike.prefab).</summary>
	[Property] public GameObject PlayerPrefab { get; set; }

	/// <summary>Start an online session automatically when the game starts.</summary>
	[Property] public bool StartOnlineSession { get; set; } = true;

	[Property] public int MaxPlayers { get; set; } = 8;

	/// <summary>Bike colours handed out in join order.</summary>
	[Property] public List<Color> PaintColors { get; set; } = new()
	{
		new Color( 0.95f, 0.15f, 0.2f ),
		new Color( 0.15f, 0.55f, 1f ),
		new Color( 0.2f, 0.85f, 0.3f ),
		new Color( 1f, 0.8f, 0.1f ),
		new Color( 0.9f, 0.4f, 1f ),
		new Color( 1f, 0.5f, 0.1f ),
		new Color( 0.1f, 0.9f, 0.9f ),
		new Color( 1f, 1f, 1f ),
	};

	/// <summary>Starting outfits handed out in join order (clothing file names that ship with s&box).</summary>
	private static readonly string[][] Outfits =
	{
		new[] { "racer_helmet", "black_leather_jacket", "jeans_black", "black_boots", "fingerless_gloves" },
		new[] { "skater_helmet", "bomber_jacket", "brown_cargo_pants", "sneakers" },
		new[] { "tactical_helmet", "puffer_jacket_orange", "jeans", "army_boots" },
		new[] { "racer_helmet", "brown_leather_jacket", "loose_jeans", "trainers", "moustache" },
		new[] { "skater_helmet_camo", "hoodie_black", "trackie_bottoms_black", "blue_sneakers" },
		new[] { "hard_hat", "puffer_jacket_blue", "cargo_pants_army", "black_boots" },
		new[] { "racer_helmet", "biker_jacket", "jeans_black", "boxing_gloves_blue" },
		new[] { "skater_helmet_white", "hawaiian shirt", "shorts", "slippers" },
	};

	private int _joined;

	protected override void OnStart()
	{
		if ( StartOnlineSession && !Networking.IsActive )
		{
			Networking.CreateLobby( new LobbyConfig
			{
				MaxPlayers = MaxPlayers,
				Privacy = LobbyPrivacy.FriendsOnly,
				Name = "Bash Blvd",
			} );
		}
	}

	/// <summary>Someone has joined and finished loading (the host gets this for themselves too).</summary>
	public void OnActive( Connection channel )
	{
		if ( !PlayerPrefab.IsValid() )
		{
			Log.Warning( "Player Spawner: no Player Prefab set." );
			return;
		}

		int index = _joined++;
		var race = Scene.Get<RaceManager>();
		var spot = (Position: WorldPosition, Yaw: 0f);
		if ( race.IsValid() && race.Track.IsValid() )
			spot = race.GridSpot( race.GridOrder().Count );

		var bike = PlayerPrefab.Clone( new Transform( spot.Position + Vector3.Up * 4f, Rotation.FromYaw( spot.Yaw ) ), null, false, $"Player - {channel.DisplayName}" );

		// Name, colour and outfit before it wakes up.
		var paint = PaintColors.Count > 0 ? PaintColors[index % PaintColors.Count] : Color.White;
		if ( bike.Components.Get<RiderIdentity>( true ) is { } id )
		{
			id.DisplayName = channel.DisplayName;
			id.BikeColor = paint;
		}
		if ( bike.Components.Get<BikeAppearance>( true ) is { } look ) look.PaintColor = paint;
		// Starting picks for the garage screen (the player changes them before the race).
		var loadout = bike.Components.Get<RiderLoadout>( true ) ?? bike.Components.Create<RiderLoadout>( false );
		var people = RiderLook.People;
		if ( people.Count > 0 ) loadout.Person = RiderLook.NameOf( people[index * 3 % people.Count] );
		loadout.Outfit = RiderLook.Join( Outfits[index % Outfits.Length] );
		loadout.Vehicle = VehicleKind.MotorbikeA;
		loadout.Enabled = true;

		bike.Enabled = true;
		bike.NetworkSpawn( channel );

		// Joined during the countdown: back to the garage so the new rider can pick and gets a fair start.
		if ( race.IsValid() && race.State is RaceState.Countdown ) race.RequestRestart();
	}
}
