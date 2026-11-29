namespace BashBlvd.Race;

/// <summary>
/// Who's riding this bike: a name for the standings, and paint colours for the placeholder model.
/// </summary>
[Title( "Rider Identity" ), Category( "Bash Blvd/Race" ), Icon( "badge" )]
public sealed class RiderIdentity : Component
{
	[Property] public string DisplayName { get; set; } = "Rider";
	[Property] public Color BikeColor { get; set; } = new Color( 0.95f, 0.15f, 0.2f );
	[Property] public Color ShirtColor { get; set; } = new Color( 0.1f, 0.75f, 0.35f );
	[Property] public Color HelmetColor { get; set; } = new Color( 1f, 0.9f, 0.1f );

	protected override void OnStart() => ApplyColors();
	protected override void OnValidate() => ApplyColors();

	public void ApplyColors()
	{
		foreach ( var r in Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
		{
			switch ( r.GameObject.Name )
			{
				case "Frame":
				case "Tank":
					// The built bike paints itself (it may have a colour picked in the garage).
					if ( Components.Get<BashBlvd.Bike.BikeAppearance>( true ) is null ) r.Tint = BikeColor;
					break;
				case "Torso":
					r.Tint = ShirtColor;
					break;
				case "Head":
					r.Tint = HelmetColor;
					break;
			}
		}
	}
}
