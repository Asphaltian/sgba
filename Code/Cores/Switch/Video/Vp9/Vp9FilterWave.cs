using System.Threading;

namespace Emulotl.Switch;

public sealed class Vp9FilterWave( Vp9Frame frame )
{
	private const int GroupSize = 4;

	private readonly SemaphoreSlim _finished = new( 0 );
	private Action[] _groups = [];
	private int[] _waiting = [];
	private int _groupColumns;
	private int _remaining;

	public void Run()
	{
		_groupColumns = (frame.SuperColumns + frame.SuperRows - 2) / GroupSize + 1;
		_remaining = _groupColumns * frame.SuperRows;
		if ( _groups.Length < _remaining )
		{
			_waiting = new int[_remaining];
			_groups = new Action[_remaining];
			for ( int i = 0; i < _groups.Length; i++ )
			{
				int group = i;
				_groups[i] = () => RunFrom( group );
			}
		}

		for ( int i = 0; i < _remaining; i++ )
			_waiting[i] = (i % _groupColumns == 0 ? 0 : 1) + (i < _groupColumns ? 0 : 1);

		RunFrom( 0 );
		_finished.Wait();
	}

	private void RunFrom( int group )
	{
		while ( group >= 0 )
		{
			int row = group / _groupColumns;
			int column = group % _groupColumns;
			Filter( row, column * GroupSize - row );

			int next = column + 1 < _groupColumns && Interlocked.Decrement( ref _waiting[group + 1] ) == 0 ? group + 1 : -1;
			int below = row + 1 < frame.SuperRows && Interlocked.Decrement( ref _waiting[group + _groupColumns] ) == 0 ? group + _groupColumns : -1;
			if ( next >= 0 && below >= 0 )
				GameTask.RunInThreadAsync( _groups[below] );
			if ( Interlocked.Decrement( ref _remaining ) == 0 )
				_finished.Release();
			group = next >= 0 ? next : below;
		}
	}

	private void Filter( int row, int start )
	{
		int end = Math.Min( start + GroupSize, frame.SuperColumns );
		for ( int column = Math.Max( start, 0 ); column < end; column++ )
			frame.LoopFilter.Filter( frame.Target, row, column );
	}
}
