using System.Text.RegularExpressions;

namespace WebGame.Server.Services.Chat;

internal sealed partial class ChatMessageProcessor : IChatMessageProcessor {
	public string Process( string message ) {
		return NonWhitespaceRuns().Replace( message, static token => token.Value switch {
			":)" or ":-)" => "\U0001F642",
			":D" or ":-D" => "\U0001F603",
			";)" or ";-)" => "\U0001F609",
			":(" or ":-(" => "\U0001F641",
			":P" or ":-P" or ":p" or ":-p" => "\U0001F61B",
			":O" or ":-O" or ":o" or ":-o" => "\U0001F62E",
			":/" or ":-/" => "\U0001F615",
			":|" or ":-|" => "\U0001F610",
			":'(" => "\U0001F622",
			"<3" => "\u2764\uFE0F",
			_ => token.Value
		} );
	}

	[GeneratedRegex( @"\S+" )]
	private static partial Regex NonWhitespaceRuns();
}
