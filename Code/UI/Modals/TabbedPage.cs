namespace Emulotl;

public abstract class TabbedPage : ModalPanel
{
	protected override bool IsPage => true;

	public bool ChoosingOption => Options is { IsOpen: true };

	protected OptionDialog Options { get; set; }
	protected int Tab { get; private set; }
	protected int Row { get; private set; }
	protected bool OnTabs { get; private set; }

	protected abstract int TabCount { get; }
	protected abstract int RowCount { get; }

	protected abstract void ActivateRow( int row );

	protected virtual void AdjustRow( int row, int step )
	{
		if ( step < 0 )
			LeaveContent();
	}

	protected virtual void OnRowSelected() { }

	protected bool IsFocused( int row ) => !OnTabs && Row == row;

	protected void RevealFirstTab()
	{
		Tab = 0;
		Row = 0;
		OnTabs = true;
		Reveal();
	}

	protected void ClickTab( int tab )
	{
		FocusInput.SetMouse();
		SelectTab( tab );
	}

	private void SelectTab( int tab )
	{
		if ( Tab == tab || tab < 0 || tab >= TabCount )
			return;

		Tab = tab;
		Row = 0;
		Sound.Play( UiSound.Move );
	}

	protected void SelectFirstRow() => Row = 0;

	protected void Hover( int row )
	{
		FocusInput.SetMouse();
		OnTabs = false;
		Row = row;
	}

	private void SelectRow( int row )
	{
		if ( Row == row || row < 0 || row >= RowCount )
			return;

		Row = row;
		Sound.Play( UiSound.Move );
		OnRowSelected();
	}

	private void EnterContent()
	{
		OnTabs = false;
		Row = 0;
		Sound.Play( UiSound.Move );
	}

	private void LeaveContent()
	{
		OnTabs = true;
		Sound.Play( UiSound.Move );
	}

	protected override void OnNavigate( FocusInput.NavTriggers nav )
	{
		int step = nav.Down ? 1 : nav.Up ? -1 : 0;
		if ( ChoosingOption )
			Options.Move( step );
		else if ( OnTabs && nav.Right )
			EnterContent();
		else if ( OnTabs )
			SelectTab( Tab + step );
		else if ( step != 0 )
			SelectRow( Row + step );
		else
			AdjustRow( Row, nav.Right ? 1 : -1 );
	}

	protected override void OnAccept()
	{
		if ( ChoosingOption )
			Options.Accept();
		else if ( OnTabs )
			EnterContent();
		else
			ActivateRow( Row );
	}

	protected override void OnBack()
	{
		if ( ChoosingOption )
			Options.Close();
		else if ( OnTabs )
			Hide();
		else
			LeaveContent();
	}

	protected override int BuildHash() => HashCode.Combine( RootClass, FocusInput.UseGamepad, Tab, Row, OnTabs, ChoosingOption );
}
