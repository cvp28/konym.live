using Hv2UI;
using konym.live;
using konym.live.Components;
using konym.live.Pages;
using konym.live.Pages.Testing;
using konym.live.Pages.Zones;
using konym.live.textmode.UI;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.HttpOverrides;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUglify.Helpers;
using Spectre.Console;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Utf8StringInterpolation;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents();
builder.Services.AddWebOptimizer(pipeline =>
{
	pipeline.AddCssBundle("/style/site.min.css",
		"/style/contextmenu.css",
		"/style/mp3player.css",
		"/style/chat.css",
		"/style/body.css",
		"/style/fonts.css",
		"/style/navbar.css");

	pipeline.MinifyCssFiles();
});

// Needed for the active users counter to work
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
	options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

	options.ForwardedForHeaderName = "CF-Connecting-IP";

	// Clear default restrictions if your proxy/tunnel isn't using standard loopback defaults
	// Warning: Only do this if your app is strictly firewalled from direct public access
	options.KnownIPNetworks.Clear();
	options.KnownProxies.Clear();
});

var app = builder.Build();
app.UseWebSockets();
app.UseWebOptimizer();
app.UseStaticFiles();
app.MapStaticAssets();
app.UseForwardedHeaders();

app.MapGet("/bedroom-light-on", async (HttpContext ctx) =>
{
	using var client = new UdpClient("wiz_bc4853.lan", 38899);

	var bytes = Encoding.UTF8.GetBytes("""{"id":1,"method":"setState","params":{"state":true}}""");
	await client.SendAsync(bytes, bytes.Length);
});

app.MapGet("/bedroom-light-off", async (HttpContext ctx) =>
{
	using var client = new UdpClient("wiz_bc4853.lan", 38899);

	var bytes = Encoding.UTF8.GetBytes("""{"id":1,"method":"setState","params":{"state":false}}""");
	await client.SendAsync(bytes, bytes.Length);
});

app.MapPost("/frag/active-users", (HttpContext ctx) =>
{
	Globals.PingActive(ctx.Connection.RemoteIpAddress, ctx.Request.Headers);

	AnsiConsole.Clear();
	AnsiConsole.WriteLine("/frag/active-users\n");

	var table = new Table();
	table.AddColumns("Status", "IP Address", "Country", "URL", "Last Ping", "Valid");

	var TotalVisits = Globals.ActiveUsers.Count(user => user.Value.Valid);
	var ActiveUsers = Globals.ActiveUsers.Where(user => user.Value.Active);
	var InactiveUsers = Globals.ActiveUsers.Where(user => !user.Value.Active);

	foreach (var user in ActiveUsers)
		table.AddRow(
			"[green]ACTIVE[/]",
			user.Key.ToString(),
			user.Value.Country,
			user.Value.Where,
			$"{user.Value.LastPing:d} {user.Value.LastPing:t}",
			user.Value.Valid.ToString()
		);

	foreach (var user in InactiveUsers)
		table.AddRow(
			"[red]INACTIVE[/]",
			user.Key.ToString(),
			user.Value.Country,
			user.Value.Where,
			$"{user.Value.LastPing:d} {user.Value.LastPing:t}",
			user.Value.Valid.ToString()
		);

	AnsiConsole.Write(table);

	return new RazorComponentResult<ActiveUsersBadge>();
});

app.MapGet("/frag/active-users-table", (HttpContext ctx) => new RazorComponentResult<ActiveUsersTable>());

app.MapGet("/frag/random-song", () => Globals.RandomMp3File);

app.MapGet("/frag/get-server-power-info", (HttpContext ctx) =>
{
	var uptime = DateTime.Now - Process.GetCurrentProcess().StartTime;
	Kernel32.GetSystemPowerStatus(out var status);

	return Results.Text(
		$"""
		{uptime.TotalHours:F0} hours, {uptime.Minutes} minutes, {uptime.Seconds} seconds<br />
		{(status.BatteryLifePercent != 255 ? $"{status.BatteryLifePercent}%" : "N/A")}<br />
		{(status.ACLineStatus == 1 ? "Yes" : "No")}
		""",
		"text/html",
		Encoding.UTF8
		);
});

app.MapGet("/frag/mp3-list", (HttpContext ctx) => new RazorComponentResult<Mp3List>());

app.MapGet("frag/changelog-search", APIUtils.ChangelogSearchHandler);
app.MapGet("frag/get-changelog", APIUtils.GetChangelogHandler);

app.MapGet("/frag/xterm-core", () => Results.Redirect("https://esm.unpkg.com/@xterm/xterm/lib/xterm.js"));
app.MapGet("/frag/xterm-fit-addon", () => Results.Redirect("https://esm.unpkg.com/@xterm/addon-fit/lib/addon-fit.js"));
app.MapGet("/frag/xterm-attach-addon", () => Results.Redirect("https://esm.unpkg.com/@xterm/addon-attach/lib/addon-attach.js"));
app.MapGet("/frag/xterm-webgl-addon", () => Results.Redirect("https://esm.unpkg.com/@xterm/addon-webgl/lib/addon-webgl.js"));
app.MapGet("/frag/xterm-canvas-addon", () => Results.Redirect("https://esm.unpkg.com/@xterm/addon-canvas/lib/addon-canvas.js"));

const byte MSG_CTRL = 0x00;
const byte MSG_TERM = 0x01;

app.Map("/chat-ws", async (HttpContext ctx) =>
{
	// If not a websocket request OR if user is already connected
	if (!ctx.WebSockets.IsWebSocketRequest) return Results.BadRequest();

	var TryUser = ctx.TryGetActiveUser();
	if (TryUser is not null && (!TryUser.Valid || TryUser.HasChatSession)) return Results.BadRequest("User is not valid yet or is already in chat");

	using var socket = await ctx.WebSockets.AcceptWebSocketAsync();

	var hv2 = new Hv2App(120, 30, true);

	hv2.Layers.Add("Main", new BadAppleLayer(ctx, hv2, true));
	hv2.Layers.Add("Nickname", new NicknameLayer(ctx, hv2, false));
	hv2.Layers.Add("Chat", new ChatLayer(ctx, hv2, false));
	
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].HasChatSession = true;
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].Hv2Instance = hv2;
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].ChatNickname = string.Empty;

	var InputTaskCanceller = new CancellationTokenSource();

	// Input from client task
	var InputTask = Task.Run(async delegate
	{
		// This is bound to break eventually 🫠
		byte[] InputBuffer = new byte[1024];

		while (socket.State == WebSocketState.Open)
		{
			WebSocketReceiveResult recv;

			try
			{
				recv = await socket.ReceiveAsync(new(InputBuffer), InputTaskCanceller.Token);

				if (recv.MessageType == WebSocketMessageType.Close)
				{
					hv2.SignalExit();
					return;
				}
			}
			catch (OperationCanceledException)
			{
				hv2.SignalExit();
				return;
			}

			switch (InputBuffer[0])
			{
				case MSG_CTRL:
					CtrlHandler(ctx.Connection.Id, InputBuffer[1..recv.Count]);
					break;

				case MSG_TERM:
					TermHandler(ctx.Connection.Id, InputBuffer[1..recv.Count]);
					break;
			}

			void CtrlHandler(string ID, byte[] Payload)
			{
				//	var json = Encoding.UTF8.GetString(Payload);
				//	var obj = JObject.Parse(json);
				//	
				//	switch (obj.SelectToken("type").ToString())
				//	{
				//		case "beep":
				//			Console.Beep();
				//			break;
				//	}
			}

			void TermHandler(string ID, byte[] Payload)
			{
				var rcvd = Encoding.UTF8.GetString(Payload);

				ConsoleKeyInfo cki = rcvd switch
				{
					"\e[A" => new(' ', ConsoleKey.UpArrow, false, false, false),
					"\e[B" => new(' ', ConsoleKey.DownArrow, false, false, false),
					"\e[C" => new(' ', ConsoleKey.RightArrow, false, false, false),
					"\e[D" => new(' ', ConsoleKey.LeftArrow, false, false, false),
					"\u007f" => new(' ', ConsoleKey.Backspace, false, false, false),

					"\r" or
					"\n" or
					"\r\n" => new(' ', ConsoleKey.Enter, false, false, false),

					_ => default
				};

				if (cki == default)
				{
					foreach (char c in rcvd)
						hv2.InputBuffer.Enqueue(new(c, ConsoleKey.None, false, false, false));
				}
				else
				{
					hv2.InputBuffer.Enqueue(cki);
				}
			}
		}
	});

	// Output to client task
	hv2.OnRendererOutput = async delegate (Utf8StringBuffer buf)
	{
		try
		{
			// nice and inefficient
			var arr = new byte[buf.WrittenCount + 1];
			arr[0] = MSG_TERM;
			Array.Copy(buf.ToArray(), 0, arr, 1, buf.WrittenCount);

			await socket.SendAsync(new(arr), WebSocketMessageType.Binary, true, CancellationToken.None);
		}
		catch (Exception)
		{
			hv2.SignalExit();
			return;
		}
	};

	// Run Hv2 synchronously
	hv2.Run();

	// Cleanup socket
	await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Hv2 instance exited", CancellationToken.None);

	// Cleanup input task
	InputTaskCanceller.Cancel();
	await InputTask;

	// Cleanup Hv2 instance
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].Hv2Instance = null;
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].HasChatSession = false;
	Globals.ActiveUsers[ctx.Connection.RemoteIpAddress].ChatNickname = string.Empty;

	return Results.Ok();

});

// Simple pages
app.MapGet("/", APIUtils.DefaultPartialOrFullHandler<IndexPage>);
app.MapGet("/ai", APIUtils.DefaultPartialOrFullHandler<AIPage>);
app.MapGet("/about", APIUtils.DefaultPartialOrFullHandler<AboutPage>);
app.MapGet("/zones", APIUtils.DefaultPartialOrFullHandler<ZonesPage>);
app.MapGet("/i-made-this", APIUtils.DefaultPartialOrFullHandler<IMadeThisPage>);
app.MapGet("/shadez-2-full", APIUtils.DefaultPartialOrFullHandler<Shadez2FullPage>);
app.MapGet("/active-users", APIUtils.DefaultPartialOrFullHandler<ActiveUsersPage>);

// Hidden pages
app.MapGet("/test-page", APIUtils.DefaultPartialOrFullHandler<TestPage>);
app.MapGet("/nothing-yet", APIUtils.DefaultPartialOrFullHandler<NothingYetPage>);

// Complicated pages
app.MapGet("/zones/technology", APIUtils.ZoneHandler<TechnologyZonePage>);
app.MapGet("/zones/life", APIUtils.ZoneHandler<LifeZonePage>);
app.MapGet("/zones/cars-and-bikes", APIUtils.ZoneHandler<CarsAndBikesZonePage>);

Globals.BuildChangelogCache();
Globals.Mp3FilesRefreshTask = Task.Run(Globals.Mp3FilesRefreshProc);
Globals.BadAppleLoadTask = Task.Run(Globals.LoadBadAppleFrames);

app.Run();

public static class Globals
{
	public static readonly Dictionary<DateOnly, MarkupString> ChangelogCache = [];

	public static readonly ConcurrentDictionary<IPAddress, User> ActiveUsers = [];

	public static string RandomMp3File => Mp3Files.ElementAt(new Random().Next(Mp3Files.Count));
	public static ConcurrentBag<string> Mp3Files = [""];
	public static Task Mp3FilesRefreshTask;

	public static string[] BadAppleFrames;
	public static Task BadAppleLoadTask;

	public static User TryGetActiveUser(this HttpContext ctx) => ActiveUsers.TryGetValue(ctx.Connection.RemoteIpAddress, out var User) ? User : null;

	public static async void PingActive(IPAddress RemoteAddress, IHeaderDictionary Headers)
	{
		var TryUser = ActiveUsers.TryGetValue(RemoteAddress, out var user) ? user : null;

		if (TryUser is null)
		{
			string Country = Headers.TryGetValue("CF-IPCountry", out var country) ? country : "<unknown>";

			// Add new visit to the tracker
			var visit = new User
			{
				IP = RemoteAddress,
				Country = Country,
				Where = Headers.TryGetValue("Hx-Current-Url", out var where) ? where : "/",
				LastPing = DateTime.Now,

				// Don't consider this visit valid until the user has pinged at least once, to avoid counting bots and scrapers
				Valid = false
			};

			ActiveUsers[RemoteAddress] = visit;
		}
		else
		{
			TryUser.LastPing = DateTime.Now;
			TryUser.Valid = true;
			TryUser.Where = Headers.TryGetValue("Hx-Current-Url", out var where) ? where : "/";
		}
	}

	public static void BuildChangelogCache()
	{
		var ChangelogDir = @".\ServerContent\updates";
		var ChangelogFiles = Directory.GetFiles(ChangelogDir, "*.md", SearchOption.TopDirectoryOnly);

		foreach (var file in ChangelogFiles)
		{
			var Filename = Path.GetFileNameWithoutExtension(file);
			var Content = File.ReadAllText(file);

			if (DateOnly.TryParse(Filename, out var date))
				ChangelogCache[date] = new(Markdig.Markdown.ToHtml(Content));
		}
	}

	public static async void Mp3FilesRefreshProc()
	{
		while (true)
		{
			Mp3Files.Clear();
			var files = Directory.GetFiles(@".\wwwroot\mp3\", "*.mp3", SearchOption.AllDirectories);

			foreach (var file in files)
				Mp3Files.Add(file[9..]);

			await Task.Delay(5000);
		}
	}

	public static void LoadBadAppleFrames()
	{
#if DEBUG
		var FramePaths = Directory.GetFiles(@"D:\konym.live\TextModeApp\bad_apple_frames_ascii");
#else
		var FramePaths = Directory.GetFiles(@".\ServerContent\bad_apple_frames_ascii");
#endif
		BadAppleFrames = new string[FramePaths.Length];

		for (int i = 0; i < FramePaths.Length; i++)
			BadAppleFrames[i] = File.ReadAllText(FramePaths[i]);
	}
}

public static partial class Kernel32
{
	[LibraryImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetSystemPowerStatus(out SystemPowerStatus sps);

	[StructLayout(LayoutKind.Sequential)]
	public struct SystemPowerStatus
	{
		public byte ACLineStatus;
		public byte BatteryFlag;
		public byte BatteryLifePercent;
		public byte Reserved1;
		public int BatteryLifeTime;
		public int BatteryFullLifeTime;
	}
}

public class User
{
	public IPAddress IP;
	public string Country;
	public string Where;
	public DateTime LastPing;
	public bool Valid;

	public bool HasChatSession;
	public Hv2App Hv2Instance;
	public string ChatNickname;

	public bool Active => Valid && (DateTime.Now - LastPing).TotalSeconds < 30;
}