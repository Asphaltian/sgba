using Sandbox.UI;

namespace Emulotl;

public sealed class KeyboardField : TextEntry
{
	public TextPrompt Prompt { get; set; }

	[Parameter] public Action Edited { get; set; }
	[Parameter] public Action Submitted { get; set; }
	[Parameter] public Action Escaped { get; set; }

	public override bool CanEnterCharacter( char letter ) => Prompt?.Allows( letter ) == true;

	public override void OnButtonTyped( ButtonEvent e )
	{
		if ( e.Button is "enter" or "pad_enter" && (e.HasCtrl || Prompt is not { AllowsLineBreaks: true }) )
		{
			e.StopPropagation = true;
			Submitted?.Invoke();
			return;
		}

		int caret = CaretPosition;
		base.OnButtonTyped( e );
		if ( caret != CaretPosition )
			Edited?.Invoke();
	}

	protected override void OnEscape( PanelEvent e )
	{
		e.StopPropagation();
		Escaped?.Invoke();
	}

	public override void OnValueChanged()
	{
		base.OnValueChanged();
		Edited?.Invoke();
	}

	public void Load( TextEdit edit )
	{
		Text = edit.Text;
		CaretPosition = edit.Caret;
	}

	public bool Erase()
	{
		if ( Label.HasSelection() )
		{
			Label.ReplaceSelection( string.Empty );
		}
		else if ( CaretPosition > 0 )
		{
			Label.MoveCaretPos( -1 );
			Label.RemoveText( CaretPosition, 1 );
		}
		else
		{
			return false;
		}

		OnValueChanged();
		return true;
	}

	public bool MoveCaret( int step )
	{
		int caret = CaretPosition;
		Label.MoveCaretPos( step );
		if ( caret == CaretPosition )
			return false;

		Edited?.Invoke();
		return true;
	}
}
