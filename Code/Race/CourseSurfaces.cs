namespace BashBlvd.Race;

/// <summary>
/// Puts the real grass and street textures on the course when the game starts.
///
/// The course was built from hundreds of tinted boxes, and a texture on a box restarts at every box,
/// which shows as seams and mismatched patterns (worst where the cross streets meet the road).
/// So instead of texturing the boxes, this builds one continuous surface over the tops of all the
/// road pieces (and one over the ground) with the texture laid out by world position. The pattern
/// then runs on unbroken across every piece, bend and intersection. The boxes keep their collision.
/// </summary>
public static class CourseSurfaces
{
	public const string GrassMaterial = "materials/bash/grass.vmat";
	public const string StreetMaterial = "materials/bash/street.vmat";

	/// <summary>How big one repeat of each texture is, in inches.</summary>
	public const float GrassTile = 400f;
	public const float StreetTile = 300f;

	// The road pieces were tinted this asphalt grey when the course was built (lane lines are white/yellow).
	private static readonly Color Asphalt = new( 0.2f, 0.21f, 0.23f );

	private const string SurfaceName = "Course Surface";

	public static void Apply( Scene scene )
	{
		var grass = Material.Load( GrassMaterial );
		var street = Material.Load( StreetMaterial );
		if ( grass is null || street is null ) return;

		// Built before (e.g. after a code reload): start again.
		foreach ( var old in scene.GetAllObjects( true ).Where( g => g.Name.StartsWith( SurfaceName ) ).ToList() ) old.Destroy();

		var streetTops = new List<ModelRenderer>();
		var grassTops = new List<ModelRenderer>();
		// Include pieces already hidden by an earlier pass (their renderer is disabled).
		foreach ( var go in scene.GetAllObjects( true ).ToList() )
		{
			var r = go.Components.Get<ModelRenderer>( true );
			if ( r is null || r is SkinnedModelRenderer || r.Model is null ) continue;
			var name = go.Name;

			if ( name == "Grass" ) { grassTops.Add( r ); r.Enabled = false; }
			else if ( name == "Hill" )
			{
				// Round grassy mounds: texture the mound itself.
				r.MaterialOverride = Tiled( grass, r, GrassTile );
				r.Tint = Color.White;
			}
			else if ( name is "Hill Up" or "Hill Top" or "Hill Down" or "Hill Fill" )
			{
				// Road over a hill: keep the block (its sides show) and lay the road surface over its top.
				r.MaterialOverride = Tiled( street, r, StreetTile );
				r.Tint = Color.White;
				if ( name != "Hill Fill" ) streetTops.Add( r );
			}
			else if ( name == "Paint" && (Near( r.Tint, Asphalt ) || go.Tags.Has( "street_surface" )) )
			{
				go.Tags.Add( "street_surface" );   // remember it even after the tint is gone
				streetTops.Add( r );
				r.Enabled = false;
			}
		}

		Build( "Street", streetTops, street, StreetTile, 0.05f );
		Build( "Grass", grassTops, grass, GrassTile, 0f );
	}

	/// <summary>One mesh covering the top face of every piece, textured by world position.</summary>
	private static void Build( string what, List<ModelRenderer> pieces, Material material, float tile, float lift )
	{
		if ( pieces.Count == 0 ) return;
		var verts = new List<SimpleVertex>( pieces.Count * 4 );
		var indices = new List<int>( pieces.Count * 6 );
		var bounds = new BBox( pieces[0].WorldPosition, pieces[0].WorldPosition );

		foreach ( var r in pieces )
		{
			var b = r.Model.Bounds;
			var t = r.WorldTransform;
			var up = t.Rotation.Up;
			Vector3 Corner( float x, float y ) => t.PointToWorld( new Vector3( x, y, b.Maxs.z ) ) + up * lift;
			var c = new[] { Corner( b.Mins.x, b.Mins.y ), Corner( b.Maxs.x, b.Mins.y ), Corner( b.Maxs.x, b.Maxs.y ), Corner( b.Mins.x, b.Maxs.y ) };

			int start = verts.Count;
			foreach ( var p in c )
			{
				verts.Add( new SimpleVertex( p, up, Vector3.Forward, new Vector2( p.x / tile, -p.y / tile ) ) );
				bounds = bounds.AddPoint( p );
			}
			// Two triangles, wound to face up.
			indices.AddRange( new[] { start, start + 1, start + 2, start, start + 2, start + 3 } );
		}

		var mesh = new Mesh( material );
		mesh.CreateVertexBuffer( verts.Count, SimpleVertex.Layout, verts );
		mesh.CreateIndexBuffer( indices.Count, indices );
		mesh.Bounds = bounds;

		var go = new GameObject( true, $"{SurfaceName} ({what})" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		go.Components.Create<ModelRenderer>().Model = Model.Builder.AddMesh( mesh ).Create();
	}

	/// <summary>A copy of the material that repeats about every <paramref name="tile"/> inches across the piece.</summary>
	private static Material Tiled( Material material, ModelRenderer r, float tile )
	{
		var size = r.Model.Bounds.Size * r.WorldScale;
		var copy = material.CreateCopy();
		copy.Set( "g_vTexCoordScale", new Vector2( MathF.Max( 1f, MathF.Round( size.x / tile ) ), MathF.Max( 1f, MathF.Round( size.y / tile ) ) ) );
		return copy;
	}

	private static bool Near( Color a, Color b ) => MathF.Abs( a.r - b.r ) + MathF.Abs( a.g - b.g ) + MathF.Abs( a.b - b.b ) < 0.05f;
}
