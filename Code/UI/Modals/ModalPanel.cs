namespace Emulotl;

public abstract class ModalPanel : PanelComponent
{
	private readonly FocusInput _input = new();
	private bool _openedThisFrame;

	public bool IsVisible { get; private set; }

	protected virtual string RootName => "dialog-root";
	protected string RootClass => IsVisible ? RootName + " visible" : RootName;

	public void Hide()
	{
		if ( !IsVisible )
			return;

		IsVisible = false;
		Sound.Play( "ui.popup.message.close" );
		OnHidden();
	}

	protected void Reveal()
	{
		IsVisible = true;
		_openedThisFrame = true;
		_input.Begin();
		Sound.Play( "ui.popup.message.open" );
	}

	protected void HideWithMouse()
	{
		FocusInput.SetMouse();
		Hide();
	}

	protected virtual void OnHidden() { }

	protected virtual void OnNavigate( FocusInput.NavTriggers nav ) { }

	protected virtual void OnAccept() { }

	protected virtual void OnBack() => Hide();

	protected override void OnUpdate()
	{
		if ( !IsVisible || FocusInput.IsSuspended )
			return;

		if ( _openedThisFrame )
		{
			_openedThisFrame = false;
			return;
		}

		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			OnBack();
			return;
		}

		var nav = _input.Tick();
		if ( nav.Any )
			OnNavigate( nav );

		if ( Input.Pressed( "UI_Accept" ) )
		{
			FocusInput.SetGamepad();
			OnAccept();
		}
		else if ( Input.Pressed( "UI_Back" ) )
		{
			FocusInput.SetGamepad();
			OnBack();
		}
	}
}
