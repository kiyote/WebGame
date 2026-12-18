using WebGame.Game;

namespace WebGame.Server.Scene.Blueprints;

internal interface IShipBlueprintManager {
	void Attach( string id, ShipBlueprint blueprint );
}
