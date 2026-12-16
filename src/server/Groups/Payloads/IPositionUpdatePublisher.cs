using System.Numerics;

namespace WebGame.Server.Groups.Payloads;

internal interface IPositionUpdatePublisher {
	ValueTask EnqueueAsync(
		BatchedGroup group,
		int objectId,
		long tick,
		float heading,
		Vector2 position,
		Vector2 velocity,
		CancellationToken cancellationToken = default
	);
}
