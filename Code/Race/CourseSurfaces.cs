namespace BashBlvd.Race;

/// <summary>
/// Puts the real grass and street textures on the course when the game starts.
/// The course was built from tinted boxes; this swaps the ground and grassy mounds to the grass
/// material and the road (and the road over the hills) to the street material.
/// Each piece gets the texture repeated to suit its size (a tile every <see cref="GrassTile"/> /
/// <see cref="StreetTile"/> inches), so long road pieces and the huge ground don't stretch it.
/// </summary>
public static class CourseSurfaces
{
	public const string GrassMaterial = "materials/bash/grass.vmat";
	public const string StreetMaterial = "materials/bash/street.vmat";

	/// <summary>How big one repeat of each texture is, in inches.</summary>
	public const float GrassTile = 220f;
	public const float StreetTile = 160f;

	// The road pieces were tinted this asphalt grey when the course was built (lane lines are white/yellow).
	private static readonly Color Asphalt = new( 0.2f, 0.21f, 0.23f );

	public static void Apply( Scene scene )
	{
		var grass = Material.Load( GrassMaterial );
		var street = Material.Load( StreetMaterial );
		if ( grass is null || street is null ) return;

		var cache = new Dictionary<(Material, int, int), Material>();
		foreach ( var r in scene.GetAllComponents<ModelRenderer>() )
		{
			if ( r is SkinnedModelRenderer ) continue;
			var name = r.GameObject.Name;
			Material use = null;
			if ( name is "Grass" or "Hill" ) use = grass;
			else if ( name is "Hill Up" or "Hill Top" or "Hill Down" or "Hill Fill" ) use = street;
			else if ( name == "Paint" && (Near( r.Tint, Asphalt ) || r.GameObject.Tags.Has( "street_surface" )) ) use = street;
			if ( use is null || r.Model is null ) continue;

			// Repeat the texture across the piece's top face: its length (X) and width (Y) in inches.
			var size = r.Model.Bounds.Size * r.WorldScale;
			float tile = use == grass ? GrassTile : StreetTile;
			int u = Math.Max( 1, (int)MathF.Round( size.x / tile ) );
			int v = Math.Max( 1, (int)MathF.Round( size.y / tile ) );
			if ( !cache.TryGetValue( (use, u, v), out var tiled ) )
			{
				tiled = use.CreateCopy();
				tiled.Set( "g_vTexCoordScale", new Vector2( u, v ) );
				cache[(use, u, v)] = tiled;
			}

			r.MaterialOverride = tiled;
			r.Tint = Color.White;
			if ( use == street ) r.GameObject.Tags.Add( "street_surface" ); // remember it once the tint is gone
		}
	}

	private static bool Near( Color a, Color b ) => MathF.Abs( a.r - b.r ) + MathF.Abs( a.g - b.g ) + MathF.Abs( a.b - b.b ) < 0.05f;
}
