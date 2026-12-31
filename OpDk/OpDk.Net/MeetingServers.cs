namespace OpDk;

/// <summary>MQTT servers where players of a room find each other over the internet. The game itself never passes through them.</summary>
public static class MeetingServers {
	/// <summary>Public servers, free for everyone and without any promise.</summary>
	public static IReadOnlyList<string> Public => MiniMqtt.PublicBrokers;
	internal static string[] All { get; private set; } = MiniMqtt.PublicBrokers;

	/// <summary>Your own servers as "address:port", the same ones for all players. None: rooms work in the local network
	/// and with addresses reachable from outside only.</summary>
	public static void Use(params string[] servers) => All = [.. servers];
}
