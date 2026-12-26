using System.Threading.Tasks;
using Sandbox.UI;

namespace Emulotl;

public abstract class ListPage : Panel
{
	public const int RowsPerPage = 8;

	protected const float RowHeight = 88f;

	[Parameter] public string Topic { get; set; }

	public bool IsOpen { get; private set; }
	public bool HasItems => Count > 0;

	protected VirtualList Rows { get; set; }
	protected int SelectedRow { get; private set; }
	protected bool IsBusy { get; private set; }

	protected abstract int Count { get; }
	protected abstract bool HasLoaded { get; }

	protected string RootClass => IsOpen ? "page-root visible" : "page-root";
	protected string Title => $"#{Topic}.title";
	protected string Status => $"#{Topic}.{(IsBusy ? "loading" : HasLoaded ? "empty" : "failed")}";

	public abstract void Activate();

	protected abstract Task LoadAsync();

	protected virtual bool IsHeading( int row ) => false;

	public void Open()
	{
		IsOpen = true;
		_ = RunAsync( LoadAsync );
	}

	public void Close() => IsOpen = false;

	public void Select( int step )
	{
		if ( !HasItems )
			return;

		int next = Math.Clamp( SelectedRow + step, 0, Count - 1 );
		if ( IsHeading( next ) )
			next += step == -1 && next > 0 ? -1 : 1;

		if ( next == SelectedRow )
			return;

		SelectedRow = next;
		bool showsHeading = step < 0 && next > 0 && IsHeading( next - 1 );
		ScrollFade.ShowRow( Rows, showsHeading ? next - 1 : next, Count );
		Sound.Play( UiSound.Move );
	}

	protected void Hover( int row )
	{
		FocusInput.SetMouse();
		SelectedRow = row;
	}

	protected void Click( int row )
	{
		Hover( row );
		Activate();
	}

	protected async Task RunAsync( Func<Task> work )
	{
		if ( IsBusy )
			return;

		IsBusy = true;
		try
		{
			await work();
			if ( SelectedRow >= Count || IsHeading( SelectedRow ) )
				SelectedRow = HasItems && IsHeading( 0 ) ? 1 : 0;
		}
		catch ( Exception ex )
		{
			Log.Warning( $"[Emulotl] The {Topic} page failed: {ex.Message}" );
		}
		finally
		{
			IsBusy = false;
		}
	}

	protected override int BuildHash() => HashCode.Combine( Topic, IsOpen, IsBusy, HasLoaded, Count, SelectedRow );
}
