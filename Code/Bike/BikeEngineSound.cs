namespace BashBlvd.Bike;

/// <summary>
/// Motorbike engine noise. Plays a real recording (see <see cref="Recording"/>) by following its sections:
/// it idles at a standstill, moves through the recording's acceleration as the bike speeds up, holds
/// the top-speed stretch at full speed, and plays the slow-down when you back off.
/// Short overlapping snippets are taken from the matching point, so it moves smoothly between sections.
/// If the recording can't be loaded, it falls back to a rumble made in code.
/// Every bike has one, so you hear riders around you as well as your own.
///
/// Recording: "Motorcycle" by mangowylder (via Pixabay, Pixabay Content License — free for
/// commercial use, no attribution required; not to be redistributed as a standalone file).
/// </summary>
[Title( "Bike Engine Sound" ), Category( "Bash Blvd/Bike" ), Icon( "volume_up" )]
public sealed class BikeEngineSound : Component
{
	[RequireComponent] public BikeController Bike { get; set; }

	[Property, Range( 0f, 1f )] public float Volume { get; set; } = 0.6f;

	/// <summary>Engine recording to loop. Leave empty to use the sound made in code.</summary>
	[Property, Group( "Recording" )] public string Recording { get; set; } = "sounds/engine/city_motorcycle.vsnd";
	/// <summary>Sections of the recording, in seconds.</summary>
	[Property, Group( "Recording" )] public Vector2 IdleSection { get; set; } = new( 0.3f, 1.9f );
	[Property, Group( "Recording" )] public Vector2 AccelerateSection { get; set; } = new( 2f, 6f );
	[Property, Group( "Recording" )] public Vector2 TopSpeedSection { get; set; } = new( 6f, 11f );
	[Property, Group( "Recording" )] public Vector2 SlowDownSection { get; set; } = new( 11f, 13f );
	/// <summary>Fraction of top speed at which the sound reaches the top-speed section.</summary>
	[Property, Group( "Recording" ), Range( 0.5f, 1f )] public float TopSpeedFrom { get; set; } = 0.9f;

	[Property, Group( "Tone" )] public int Gears { get; set; } = 5;

	/// <summary>Code-made fallback: firing rate at idle and at the top of each gear.</summary>
	[Property, Group( "Fallback Tone" )] public float IdleRate { get; set; } = 22f;
	[Property, Group( "Fallback Tone" )] public float RedlineRate { get; set; } = 95f;
	[Property, Group( "Fallback Tone" ), Range( 0f, 1f )] public float Grit { get; set; } = 0.35f;

	/// <summary>Distance at which other riders' engines fade to nothing.</summary>
	[Property] public float HearingRange { get; set; } = 4000f;

	private const int SampleRate = 44100;
	private const float BufferSeconds = 0.08f;

	// The recording is decoded once and shared by every bike.
	private static readonly Dictionary<string, (float[] Samples, int Rate)> _cache = new();
	private static readonly HashSet<string> _loading = new();

	private SoundStream _stream;
	private SoundHandle _handle;
	private readonly short[] _buffer = new short[2048];

	// recording playback state
	private const float GrainSeconds = 0.14f;   // length of each overlapping snippet
	private double _head;                      // where in the recording we're playing (seconds)
	private double _target;                    // where the bike's state says we should be (seconds)
	private bool _targetMoves;                 // true = play on through a looping section in real time
	private Vector2 _loopSection;
	private float _loud = 0.5f;
	private bool _wasThrottle;
	private float _slowStartSpeed = 1f;
	private readonly double[] _grainPos = new double[2]; // read position of each snippet (source samples)
	private readonly double[] _grainAge = new double[2]; // how far through each snippet (output samples)
	private int _nextGrain;
	private double _sinceGrain = 1e9;

	// fallback synth state
	private double _phase;
	private float _rate, _synthLoud, _lowpass;
	private readonly Random _rng = new();

	protected override void OnEnabled()
	{
		_stream = new SoundStream( SampleRate, 1 );
		_handle = _stream.Play( 1f, 1f );
		_rate = IdleRate;
		_head = IdleSection.x + Game.Random.Float( 0f, IdleSection.y - IdleSection.x ); // so bikes don't play in unison
		_ = LoadRecording( Recording );
	}

	protected override void OnDisabled()
	{
		_handle?.Stop();
		_stream?.Dispose();
		_stream = null;
		_handle = null;
	}

	private static async Task LoadRecording( string path )
	{
		if ( string.IsNullOrEmpty( path ) || _cache.ContainsKey( path ) || !_loading.Add( path ) ) return;
		try
		{
			var file = SoundFile.Load( path );
			if ( file is null ) return;
			await file.LoadAsync();
			var raw = await file.GetSamplesAsync();
			if ( raw is null || raw.Length == 0 ) return;
			var samples = new float[raw.Length];
			for ( int i = 0; i < raw.Length; i++ ) samples[i] = raw[i] / 32768f;
			_cache[path] = (samples, file.Rate);
		}
		catch ( Exception e )
		{
			Log.Warning( $"Engine sound: couldn't load {path} ({e.Message}); using the built-in sound." );
		}
		finally
		{
			_loading.Remove( path );
		}
	}

	protected override void OnUpdate()
	{
		if ( _stream is null || _handle is null ) return;

		_handle.Position = WorldPosition + Vector3.Up * 20f;

		// The local player's own bike is always heard; others fade with distance.
		bool mine = !Bike.IsProxy && Bike.Components.Get<PlayerBikeInput>() is { Enabled: true };
		float distanceFade = 1f;
		if ( !mine && Scene.Camera is { } cam )
			distanceFade = (1f - cam.WorldPosition.Distance( WorldPosition ) / HearingRange).Clamp( 0f, 1f );
		_handle.Volume = Volume * (mine ? 1f : 0.6f * distanceFade);

		// --- What the engine is doing ---
		// On the start line (frozen) the throttle still revs the engine.
		float throttle = Bike.IsCrashed ? 0f : Bike.ThrottleAmount;
		float speedFrac = Bike.IsCrashed ? 0f : Bike.SpeedFraction;

		// Pretend gearbox: revs climb through each gear, then drop at the shift.
		float gearPos = speedFrac * Gears;
		float inGear = gearPos - MathF.Floor( MathF.Min( gearPos, Gears - 0.001f ) );
		float revs = speedFrac < 0.02f ? 0f : MathX.Lerp( 0.25f, 1f, inGear );
		if ( Bike.Frozen ) revs = throttle; // revving on the start line

		int wanted = (int)(SampleRate * BufferSeconds) - _stream.QueuedSampleCount;
		if ( wanted <= 0 ) return;

		if ( _cache.TryGetValue( Recording ?? "", out var rec ) )
			FillFromRecording( rec.Samples, rec.Rate, wanted, throttle, speedFrac, revs );
		else
			FillFromSynth( wanted, throttle, speedFrac, revs );
	}

	// ---------------------------------------------------------------- recording

	private void FillFromRecording( float[] src, int srcRate, int wanted, float throttle, float speedFrac, float revs )
	{
		// --- Pick the section of the recording that matches what the bike is doing ---
		bool onThrottle = throttle > 0.1f;
		if ( onThrottle && !_wasThrottle ) _slowStartSpeed = 1f;
		if ( !onThrottle && _wasThrottle ) _slowStartSpeed = MathF.Max( speedFrac, 0.05f );
		_wasThrottle = onThrottle;

		if ( Bike.Frozen && onThrottle )
		{
			// Revving on the start line: climb the acceleration section with the throttle.
			_targetMoves = false;
			_target = MathX.Lerp( AccelerateSection.x, AccelerateSection.y, throttle );
		}
		else if ( speedFrac < 0.03f && !onThrottle )
		{
			// Standing still: loop the idle.
			_targetMoves = true;
			_loopSection = IdleSection;
		}
		else if ( onThrottle && speedFrac >= TopSpeedFrom )
		{
			// Flat out: loop the top-speed stretch.
			_targetMoves = true;
			_loopSection = TopSpeedSection;
		}
		else if ( onThrottle )
		{
			// Speeding up: position in the acceleration section follows speed.
			_targetMoves = false;
			_target = MathX.Lerp( AccelerateSection.x, AccelerateSection.y, (speedFrac / TopSpeedFrom).Clamp( 0f, 1f ) );
		}
		else
		{
			// Off the throttle while moving: run down the slow-down section as speed drops.
			_targetMoves = false;
			float fallen = 1f - (speedFrac / _slowStartSpeed).Clamp( 0f, 1f );
			_target = MathX.Lerp( SlowDownSection.x, SlowDownSection.y, fallen );
		}

		float targetLoud = 0.55f + 0.2f * throttle;
		double step = srcRate / (double)SampleRate;       // source samples per output sample
		double grainLen = GrainSeconds * SampleRate;       // in output samples
		double hop = grainLen * 0.5;
		double dt = 1.0 / SampleRate;

		while ( wanted > 0 )
		{
			int n = Math.Min( wanted, Math.Min( _buffer.Length, _stream.MaxWriteSampleCount ) );
			if ( n <= 0 ) break;
			for ( int i = 0; i < n; i++ )
			{
				// Move the play head: on through a looping section, or glide toward the target point.
				if ( _targetMoves )
				{
					if ( _head < _loopSection.x - 0.3 || _head > _loopSection.y + 0.3 )
						_head += ((_loopSection.x - _head) * 0.0004);
					else
					{
						_head += dt;
						if ( _head > _loopSection.y ) _head = _loopSection.x;
					}
				}
				else
				{
					_head += (_target - _head) * 0.0003 + dt * 0.25;
				}
				_loud += (targetLoud - _loud) * 0.0004f;

				// Start a new snippet every half snippet-length, at the play head.
				_sinceGrain += 1;
				if ( _sinceGrain >= hop )
				{
					_sinceGrain = 0;
					_grainPos[_nextGrain] = _head * srcRate;
					_grainAge[_nextGrain] = 0;
					_nextGrain ^= 1;
				}

				// Two overlapping snippets with smooth (Hann) envelopes add up to a steady sound.
				float s = 0f;
				for ( int g = 0; g < 2; g++ )
				{
					if ( _grainAge[g] >= grainLen ) continue;
					double phase = _grainAge[g] / grainLen;
					float env = 0.5f - 0.5f * MathF.Cos( (float)(phase * Math.PI * 2.0) );
					s += Sample( src, _grainPos[g] ) * env;
					_grainPos[g] += step;
					_grainAge[g] += 1;
				}

				_buffer[i] = (short)(Math.Clamp( s * _loud, -1f, 1f ) * short.MaxValue);
			}
			_stream.WriteData( _buffer.AsSpan( 0, n ) );
			wanted -= n;
		}
	}

	private static float Sample( float[] src, double p )
	{
		if ( p < 0 ) p = 0;
		int i = (int)p;
		if ( i >= src.Length - 1 ) return src[^1];
		float f = (float)(p - i);
		return src[i] * (1f - f) + src[i + 1] * f;
	}

	// ---------------------------------------------------------------- fallback synth

	private void FillFromSynth( int wanted, float throttle, float speedFrac, float revs )
	{
		float targetRate = MathX.Lerp( IdleRate, RedlineRate, revs ) + throttle * 6f;
		float targetLoud = 0.35f + 0.45f * throttle + 0.2f * speedFrac;

		while ( wanted > 0 )
		{
			int n = Math.Min( wanted, Math.Min( _buffer.Length, _stream.MaxWriteSampleCount ) );
			if ( n <= 0 ) break;
			for ( int i = 0; i < n; i++ )
			{
				_rate += (targetRate - _rate) * 0.0006f;
				_synthLoud += (targetLoud - _synthLoud) * 0.0004f;
				_phase += _rate / SampleRate;
				if ( _phase >= 1.0 ) _phase -= 1.0;
				float p = (float)_phase;
				float pop = MathF.Exp( -p * 9f ) + 0.7f * MathF.Exp( -((p + 0.62f) % 1f) * 11f );
				float body = MathF.Sin( p * MathF.PI * 2f ) * 0.5f + MathF.Sin( p * MathF.PI * 4f ) * 0.25f;
				float noise = ((float)_rng.NextDouble() * 2f - 1f) * Grit * (0.3f + throttle) * MathF.Exp( -p * 5f );
				float raw = (pop - 0.45f) * 0.9f + body * 0.6f + noise;
				_lowpass += (raw - _lowpass) * 0.35f;
				_buffer[i] = (short)(Math.Clamp( _lowpass * _synthLoud * 0.55f, -1f, 1f ) * short.MaxValue);
			}
			_stream.WriteData( _buffer.AsSpan( 0, n ) );
			wanted -= n;
		}
	}
}
