using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Emulotl;

public sealed class LinkedSession
{
	private const int FrameWaitMilliseconds = 50;
	private const int WakeWaitMilliseconds = 2;
	private const int YieldIntervalMilliseconds = 16;

	private readonly IConsoleLink _link;
	private readonly List<LinkedConsole> _consoles = [];
	private readonly SemaphoreSlim _mainThreadWork = new( 0, 1 );
	private bool _isRunning;

	public IReadOnlyList<LinkedConsole> Consoles => _consoles;
	public LinkedConsole Local => Find( 0 );

	public LinkedSession( IConsoleLink link )
	{
		_link = link;
	}

	public LinkedConsole Find( int slot )
	{
		foreach ( LinkedConsole console in _consoles )
		{
			if ( console.Slot == slot )
				return console;
		}

		return null;
	}

	public void Start()
	{
		_isRunning = true;
		foreach ( LinkedConsole console in _consoles )
			StartConsole( console );
	}

	public void Stop()
	{
		_isRunning = false;
		foreach ( LinkedConsole console in _consoles )
			CancelConsole( console );
		foreach ( LinkedConsole console in _consoles )
			WaitForConsole( console );
	}

	public void Attach( LinkedConsole console )
	{
		if ( console.Core.MainThread is { } mainThread )
			mainThread.Queued = () => RequestMainThread( console );

		_link.Attach( console );
		_consoles.Add( console );
		if ( _isRunning )
			StartConsole( console );
	}

	public void Detach( LinkedConsole console )
	{
		CancelConsole( console );
		WaitForConsole( console );
		_consoles.Remove( console );
		_link.Detach( console );
	}

	public void GrantFrame()
	{
		foreach ( LinkedConsole console in _consoles )
		{
			if ( IsPaced( console ) )
				console.GrantFrame();
		}
	}

	public void AcceptFrame( LinkedConsole console )
	{
		if ( !IsPaced( console ) )
			console.GrantFrame();
	}

	public void RunMainThreadWork( double seconds )
	{
		foreach ( LinkedConsole console in _consoles )
			console.Core.MainThread?.RunPending();

		long start = Stopwatch.GetTimestamp();
		foreach ( LinkedConsole console in _consoles )
		{
			if ( !console.UsedMainThread )
				continue;

			console.UsedMainThread = false;
			long frame = console.FrameCount;
			while ( console.FrameCount == frame )
			{
				double remaining = seconds - Stopwatch.GetElapsedTime( start ).TotalSeconds;
				if ( remaining <= 0 )
					return;

				_mainThreadWork.Wait( TimeSpan.FromSeconds( remaining ) );
				foreach ( LinkedConsole other in _consoles )
					other.Core.MainThread?.RunPending();
			}
		}
	}

	private bool IsPaced( LinkedConsole console ) => console.IsLocal || _link.PacesEveryConsole;

	private void RequestMainThread( LinkedConsole console )
	{
		console.UsedMainThread = true;
		SignalMainThread();
	}

	private void SignalMainThread()
	{
		try { _mainThreadWork.Release(); }
		catch ( SemaphoreFullException ) { }
	}

	private void StartConsole( LinkedConsole console )
	{
		console.Cancellation = new CancellationTokenSource();
		CancellationToken token = console.Cancellation.Token;
		_ = ObserveAsync( GameTask.RunInThreadAsync( () => RunConsoleAsync( console, token ) ) );
	}

	private void CancelConsole( LinkedConsole console )
	{
		console.Cancellation?.Cancel();
		console.Cancellation = null;
		_link.Disconnect( console );
	}

	private static void WaitForConsole( LinkedConsole console )
	{
		console.Enter();
		console.Exit();
	}

	private async Task RunConsoleAsync( LinkedConsole console, CancellationToken token )
	{
		Stopwatch sinceYield = Stopwatch.StartNew();

		while ( !token.IsCancellationRequested )
		{
			if ( sinceYield.ElapsedMilliseconds >= YieldIntervalMilliseconds )
			{
				await GameTask.Yield();
				sinceYield.Restart();
			}

			if ( _link.IsWaiting( console ) )
			{
				console.WaitForWake( WakeWaitMilliseconds );
				continue;
			}

			if ( !console.TakeFrameCredit( FrameWaitMilliseconds, token ) )
				continue;

			long frame = console.FrameCount;
			console.Step( token );

			if ( console.FrameCount != frame )
				SignalMainThread();
			else if ( !_link.IsWaiting( console ) )
				await GameTask.Yield();
		}
	}

	private static async Task ObserveAsync( Task task )
	{
		try
		{
			await task;
		}
		catch ( OperationCanceledException ) { }
		catch ( Exception ex )
		{
			EmuLog.Write( LogCategory.Sio, LogLevel.Error, $"Linked console stopped: {ex.Message}\n{ex.StackTrace}" );
		}
	}
}
