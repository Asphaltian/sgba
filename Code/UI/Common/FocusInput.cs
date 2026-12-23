namespace Emulotl;

public sealed class FocusInput
{
	private const float MouseWakeThreshold = 5f;
	private const float StickDeadzone = 0.5f;
	private const float RepeatDelay = 0.4f;
	private const float RepeatRate = 0.08f;

	public readonly record struct NavTriggers( bool Up, bool Down, bool Left, bool Right )
	{
		public bool Any => Up || Down || Left || Right;
	}

	private struct HeldDirection
	{
		private bool _held;
		private float _nextRepeat;

		public bool Poll( string action, bool stick )
		{
			bool down = stick || Input.Down( action );
			if ( !down )
			{
				_held = false;
				return false;
			}

			if ( !_held )
			{
				_held = true;
				_nextRepeat = RealTime.Now + RepeatDelay;
				return true;
			}

			if ( RealTime.Now < _nextRepeat )
				return false;

			_nextRepeat = RealTime.Now + RepeatRate;
			return true;
		}
	}

	private static readonly Game.Overlay Overlay = new();

	public static bool UseGamepad { get; private set; }
	public static bool OverlayOpen => Overlay.IsOpen;
	public static bool IsSuspended => OverlayOpen || SceneFade.IsLeaving;

	private HeldDirection _up;
	private HeldDirection _down;
	private HeldDirection _left;
	private HeldDirection _right;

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
