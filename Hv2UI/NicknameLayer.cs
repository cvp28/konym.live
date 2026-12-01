using CosmoSlim;
using Hv2UI;

namespace konym.live.textmode.UI;

internal class NicknameLayer : Layer
{
	[Widget] public DrawTool dtOutput;
	[Widget] public InputField ifNickname;

	public NicknameLayer(HttpContext ctx, Hv2App Instance, bool Active) : base(Instance, Active)
	{
		dtOutput = new(OnCustomRender);

		ifNickname = new()
		{
			X = 2,
			Y = 2,
			Prompt = "> ",

			CursorBlinkIntervalMs = 1000,

			OnInputReady = OnInput,
			ClearOnSubmit = true
		};

		State["Context"] = ctx;

		AddWidgetsInternal();
	}

	private void OnInput(string Input)
	{
		if (Input.Length == 0) return;

		if (Globals.ActiveUsers.Values.Any(user => user.ChatNickname == Input))
		{
			Instance.DoStatusMessage("That nickname has already been taken", TimeSpan.FromSeconds(5));
			return;
		}

		Instance.FocusedWidget = null;

		var ctx = State["Context"] as HttpContext;
		var User = ctx.TryGetActiveUser();

		// No checks performed here because the user should not be null if we've made it to this point
		User.ChatNickname = Input;

		Active = false;
		Instance.Layers["Chat"].Active = true;
	}

	private void OnCustomRender(Renderer r)
	{
		r.WriteAt(2, 1, "Welcome to the anonymous chat! Please enter a nickname.");
	}

	public override void OnShow()
	{
		base.OnShow();
		Instance.FocusedWidget = ifNickname;
	}
}