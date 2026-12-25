namespace Emulotl;

public sealed class FocusInput
{
	private const float MouseWakeThreshold = 5f;
	private const float StickDeadzone = 0.5f;

	public readonly record struct NavTriggers( bool Up, bool Down, bool Left, bool Right )
	{
		public bool Any => Up || Down || Left || Right;
	}

	private static readonly Game.Overlay Overlay = new();

	public static bool UseGamepad { get; private set; }
	public static bool OverlayOpen => Overlay.IsOpen;
	public static bool IsSuspended => OverlayOpen || SceneFade.IsLeaving;

	private RepeatingInput _up;
	private RepeatingInput _down;
	private RepeatingInput _left;
	private RepeatingInput _right;

	public void Begin()
	{
		_up = _down = _left = _right = default;
		ApplyCursor();
	}

	public NavTriggers Tick()
	{
		float x = Input.GetAnalog( InputAnalog.LeftStickX );
		float y = Input.GetAnalog( InputAnalog.LeftStickY );

		var triggers = new NavTriggers(
			_up.Poll( "UI_Up", y < -StickDeadzone ),
			_down.Poll( "UI_Down", y > StickDeadzone ),
			_left.Poll( "UI_Left", x < -StickDeadzone ),
			_right.Poll( "UI_Right", x > StickDeadzone ) );

		if ( triggers.Any )
			SetGamepad();
		else if ( Mouse.Delta.Length > MouseWakeThreshold )
			SetMouse();

		return triggers;
	}

	public static void SetGamepad()
	{
		UseGamepad = true;
		ApplyCursor();
	}

	public static void SetMouse()
	{
		UseGamepad = false;
		ApplyCursor();
	}

	private static void ApplyCursor()
	{
		Mouse.Visibility = UseGamepad ? MouseVisibility.Hidden : MouseVisibility.Visible;
	}
}
