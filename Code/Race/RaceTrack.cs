namespace BashBlvd.Race;

/// <summary>
/// The racing line from start (A) to finish (B). A smooth curve through <see cref="ControlPoints"/>.
/// Everything that needs to know "where am I on the course?" asks this: race progress, the finish,
/// respawning on the road, off-road slowdown and (later) computer riders following the road.
/// </summary>
[Title( "Race Track" ), Category( "Bash Blvd/Race" ), Icon( "route" )]
public sealed class RaceTrack : Component
{
	/// <summary>World positions the road passes through, start first, finish last.</summary>
	[Property] public List<Vector3> ControlPoints { get; set; } = new();

	/// <summary>Full width of the road surface in inches.</summary>
	[Property] public float RoadWidth { get; set; } = 700f;

	/// <summary>Distance between points on the smoothed path. Smaller = smoother, slower to query.</summary>
	[Property] public float SampleSpacing { get; set; } = 150f;

	/// <summary>How far along the path the start line is.</summary>
	[Property] public float StartDistance { get; set; } = 400f;

	/// <summary>How far before the path's end the finish line is.</summary>
	[Property] public float FinishFromEnd { get; set; } = 600f;

	public IReadOnlyList<Vector3> Path => _path;
	public float Length { get; private set; }
	public float FinishDistance => Length - FinishFromEnd;
	public float RaceLength => FinishDistance - StartDistance;

	private readonly List<Vector3> _path = new();
	private readonly List<float> _distances = new();

	protected override void OnAwake() => Build();

	/// <summary>Recompute the smooth path from the control points.</summary>
	public void Build()
	{
		_path.Clear();
		_distances.Clear();
		Length = 0;

		var pts = ControlPoints;
		if ( pts is null || pts.Count < 2 ) return;

		for ( int i = 0; i < pts.Count - 1; i++ )
		{
			var p0 = pts[Math.Max( i - 1, 0 )];
			var p1 = pts[i];
			var p2 = pts[i + 1];
			var p3 = pts[Math.Min( i + 2, pts.Count - 1 )];
			int steps = Math.Max( 1, (int)MathF.Ceiling( p1.Distance( p2 ) / SampleSpacing ) );
			for ( int s = 0; s < steps; s++ )
				AddPoint( CatmullRom( p0, p1, p2, p3, s / (float)steps ) );
		}
		AddPoint( pts[^1] );
	}

	private void AddPoint( Vector3 p )
	{
		if ( _path.Count > 0 ) Length += _path[^1].Distance( p );
		_path.Add( p );
		_distances.Add( Length );
	}

	private static Vector3 CatmullRom( Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t )
	{
		float t2 = t * t, t3 = t2 * t;
		return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
	}

	/// <summary>
	/// Where a position is on the course.
	/// Distance = how far along the road (0 at A). Side = signed distance from the centre line (+ is left).
	/// </summary>
	public (float Distance, float Side) Locate( Vector3 position )
	{
		if ( _path.Count < 2 ) return (0, 0);

		float bestSq = float.MaxValue, bestDist = 0, bestSide = 0;
		var flatPos = position.WithZ( 0 );
		for ( int i = 0; i < _path.Count - 1; i++ )
		{
			var a = _path[i].WithZ( 0 );
			var b = _path[i + 1].WithZ( 0 );
			var ab = b - a;
			float len = ab.Length;
			if ( len < 0.001f ) continue;
			var dir = ab / len;
			float t = Vector3.Dot( flatPos - a, dir ).Clamp( 0, len );
			var closest = a + dir * t;
			float dSq = (flatPos - closest).LengthSquared;
			if ( dSq < bestSq )
			{
				bestSq = dSq;
				bestDist = _distances[i] + t;
				var left = new Vector3( -dir.y, dir.x, 0 );
				bestSide = Vector3.Dot( flatPos - closest, left );
			}
		}
		return (bestDist, bestSide);
	}

	/// <summary>Position on the centre line and the road's heading (yaw) at a distance along the course.</summary>
	public (Vector3 Position, float Yaw) GetPointAt( float distance )
	{
		if ( _path.Count < 2 ) return (WorldPosition, 0);
		distance = distance.Clamp( 0, Length );

		int i = 0;
		while ( i < _distances.Count - 2 && _distances[i + 1] < distance ) i++;
		var a = _path[i];
		var b = _path[i + 1];
		float segLen = _distances[i + 1] - _distances[i];
		float t = segLen > 0 ? (distance - _distances[i]) / segLen : 0;
		var dir = (b - a).WithZ( 0 ).Normal;
		return (Vector3.Lerp( a, b, t ), Rotation.LookAt( dir ).Yaw());
	}

	/// <summary>Point on the course, shifted sideways from the centre line (+ is left).</summary>
	public Vector3 GetPointAt( float distance, float side )
	{
		var (pos, yaw) = GetPointAt( distance );
		return pos + Rotation.FromYaw( yaw ).Left * side;
	}

	public bool IsOffRoad( Vector3 position, float margin = 0f )
	{
		var (_, side) = Locate( position );
		return MathF.Abs( side ) > RoadWidth * 0.5f + margin;
	}

	protected override void DrawGizmos()
	{
		if ( _path.Count < 2 ) Build();
		Gizmo.Transform = global::Transform.Zero;
		Gizmo.Draw.Color = Color.Yellow;
		for ( int i = 0; i < _path.Count - 1; i++ )
			Gizmo.Draw.Line( _path[i] + Vector3.Up * 20, _path[i + 1] + Vector3.Up * 20 );
	}
}
