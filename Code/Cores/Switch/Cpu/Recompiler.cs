using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;

namespace Emulotl.Switch;

public sealed class Recompiler
{
	private const int MaxBlocks = 96;
	private const int MaxInstructions = 768;
	private const int MaxWorkers = 4;
	private const int MaxAge = 30;
	private const int MaxAgeAhead = 4;
	private const int MinWeight = 300;
	private const double SaveSeconds = 10;
	private const long WorkPerSample = 25_000;

	private sealed class Request
	{
		public BasicBlock Start;
		public BasicBlock[] Blocks;
		public StoredRegion Stored;
		public Region Region;
		public Region Replaced;
		public int Generation;
		public bool IsCovered;
	}

	private readonly CodeCache _code;
	private readonly GuestMemory _memory;

	[SkipHotload] private readonly List<Request> _requests = new();
	[SkipHotload] private readonly ConcurrentQueue<Request> _improvements = new();
	[SkipHotload] private readonly ConcurrentQueue<Request> _finished = new();
	[SkipHotload] private readonly ConcurrentQueue<ArmDecoder> _decoders = new();
	[SkipHotload] private readonly Dictionary<ulong, StoredRegion> _stored = new();
	[SkipHotload] private readonly Queue<StoredRegion> _ahead = new();
	private CodeArchive _archive;
	private bool _isChanged;
	private long _savedAt;
	private int _workers;

	public bool Immediate { get; set; }
	public int Compiled { get; private set; }
	public bool HasFinished => !_finished.IsEmpty;
	public bool IsBusy => _workers > 0;

	public Recompiler( CodeCache code, GuestMemory memory )
	{
		_memory = memory;
		_code = code;
	}

	public void Open( CodeArchive archive )
	{
		_archive = archive;
		lock ( _requests )
		{
			foreach ( StoredRegion stored in archive.Read() )
			{
				if ( ++stored.Age <= MaxAge && _stored.TryAdd( stored.Starts[0], stored ) && stored.Age <= MaxAgeAhead )
					_ahead.Enqueue( stored );
			}
		}

		for ( int i = 0; i < MaxWorkers; i++ )
			StartWorker();
	}

	public void Close()
	{
		lock ( _requests )
		{
			_requests.Clear();
			_ahead.Clear();
		}

		_improvements.Clear();
		_isChanged = true;
		_savedAt = 0;
		Save();
	}

	public void Forget()
	{
		lock ( _requests )
		{
			_requests.Clear();
			foreach ( StoredRegion stored in _stored.Values )
				stored.IsTaken = false;
		}
	}

	public void Expect( BasicBlock start )
	{
		lock ( _requests )
		{
			if ( !_stored.TryGetValue( start.Start, out StoredRegion stored ) || stored.IsTaken )
				return;

			stored.IsTaken = true;
			_requests.Add( new Request { Start = start, Stored = stored, Generation = _code.Generation } );
		}

		StartWorker();
	}

	public void Submit( BasicBlock start )
	{
		lock ( _requests )
		{
			if ( _stored.TryGetValue( start.Start, out StoredRegion stored ) && stored.IsTaken )
				return;
		}

		Submit( new Request { Start = start, Blocks = Gather( start ), Generation = _code.Generation, IsCovered = start.IsCovered } );
	}

	public void Improve( Region region ) => Submit( new Request { Start = region.Blocks[0], Blocks = region.Blocks, Replaced = region, Generation = _code.Generation } );

	private void Submit( Request request )
	{
		if ( Immediate )
		{
			Build( request );
			Install( request );
			return;
		}

		if ( request.Replaced != null )
			_improvements.Enqueue( request );
		else
			Add( request );
		StartWorker();
	}

	private void Add( Request request )
	{
		lock ( _requests )
			_requests.Add( request );
	}

	private bool TryTakeHottest( out Request request )
	{
		request = null;
		lock ( _requests )
		{
			int best = -1;
			long most = -1;
			for ( int i = 0; i < _requests.Count; i++ )
			{
				BasicBlock start = _requests[i].Start;
				long work = (long)start.Hits * start.Insts.Length + (_requests[i].Stored?.Weight ?? 0) * WorkPerSample;
				if ( work <= most )
					continue;

				best = i;
				most = work;
			}

			if ( best < 0 )
				return false;

			request = _requests[best];
			_requests[best] = _requests[^1];
			_requests.RemoveAt( _requests.Count - 1 );
			return true;
		}
	}

	private bool TryTakeStored( out Request request )
	{
		lock ( _requests )
		{
			while ( _ahead.TryDequeue( out StoredRegion stored ) )
			{
				if ( stored.IsTaken )
					continue;

				stored.IsTaken = true;
				request = new Request { Stored = stored, Generation = _code.Generation };
				return true;
			}
		}

		request = null;
		return false;
	}

	private bool HasRequests()
	{
		lock ( _requests )
			return _requests.Count > 0 || _ahead.Count > 0;
	}

	private void StartWorker()
	{
		if ( Interlocked.Increment( ref _workers ) <= MaxWorkers )
			_ = GameTask.RunInThreadAsync( Work );
		else
			Interlocked.Decrement( ref _workers );
	}

	public void InstallFinished()
	{
		while ( _finished.TryDequeue( out Request request ) )
			Install( request );
	}

	private void Work()
	{
		try
		{
			CompileNext();
		}
		finally
		{
			Interlocked.Decrement( ref _workers );
		}

		if ( HasRequests() || !_improvements.IsEmpty )
			StartWorker();
		else
			Save();
	}

	private void CompileNext()
	{
		if ( !TryTakeHottest( out Request request ) && !_improvements.TryDequeue( out request ) && !TryTakeStored( out request ) )
			return;

		if ( request.Stored != null && !TryDecode( request ) )
			return;

		BasicBlock start = request.Blocks[0];
		if ( request.Generation != _code.Generation || request.Replaced == null && start.Region != null )
			return;

		if ( request.Replaced == null && request.Stored == null && start.IsCovered && !request.IsCovered )
		{
			start.Hits = 0;
			start.IsRequested = false;
			return;
		}

		Build( request );
		request.Region.Prepare();
		foreach ( BasicBlock block in request.Blocks )
			block.IsCovered = true;
		if ( _archive != null && request.Stored == null )
			Store( request );
		_finished.Enqueue( request );
	}

	private bool TryDecode( Request request )
	{
		ulong[] starts = request.Stored.Starts;
		if ( !starts.All( _memory.HasData ) )
		{
			lock ( _requests )
				request.Stored.IsTaken = false;
			return false;
		}

		ArmDecoder decoder = TakeDecoder();
		request.Blocks = starts.Select( start => _code.Peek( start ) ?? CodeCache.Decode( _memory, decoder, start ) ).ToArray();
		_decoders.Enqueue( decoder );
		return true;
	}

	private void Store( Request request )
	{
		ulong start = request.Blocks[0].Start;
		lock ( _requests )
		{
			if ( !_stored.TryGetValue( start, out StoredRegion stored ) )
				_stored[start] = stored = new StoredRegion();
			stored.Starts = request.Blocks.Select( block => block.Start ).ToArray();
			stored.IsHot = request.Replaced != null;
			stored.IsTaken = true;
			request.Stored = stored;
			_isChanged = true;
		}
	}

	private void Save()
	{
		if ( _archive == null )
			return;

		lock ( _archive )
		{
			List<StoredRegion> regions;
			lock ( _requests )
			{
				if ( !_isChanged || Stopwatch.GetElapsedTime( _savedAt ).TotalSeconds < SaveSeconds )
					return;

				_isChanged = false;
				regions = _stored.Values
					.Where( stored => stored.CurrentWeight >= MinWeight )
					.OrderBy( stored => stored.CurrentAge )
					.ThenByDescending( stored => stored.CurrentWeight )
					.ToList();
			}

			_archive.Write( regions );
			_savedAt = Stopwatch.GetTimestamp();
		}
	}

	private ArmDecoder TakeDecoder() => _decoders.TryDequeue( out ArmDecoder decoder ) ? decoder : new ArmDecoder();

	private void Build( Request request )
	{
		ArmDecoder decoder = TakeDecoder();
		request.Region = new RegionBuilder( request.Blocks, request.Stored?.IsHot ?? request.Replaced != null, _memory, decoder, _code ).Build();
		_decoders.Enqueue( decoder );
	}

	private void Install( Request request )
	{
		if ( request.Generation != _code.Generation )
			return;

		Compiled++;
		request.Region.Samples = request.Replaced?.Samples ?? 0;
		if ( request.Stored != null )
		{
			request.Stored.Region = request.Region;
			_code.Adopt( request.Region.Blocks );
		}

		_code.Add( request.Region );
		for ( int i = 0; i < request.Region.Entries; i++ )
		{
			BasicBlock block = request.Region.Blocks[i];
			if ( block.Region != request.Replaced && i > 0 )
				continue;

			block.Entry = i;
			block.Region = request.Region;
		}

		if ( request.Replaced != null )
			_code.Replace( request.Replaced );
	}

	private BasicBlock[] Gather( BasicBlock start )
	{
		List<BasicBlock> blocks = [start];
		int length = start.Insts.Length;
		for ( int i = 0; i < blocks.Count; i++ )
		{
			BasicBlock block = blocks[i];
			Flow flow = block.Flow;
			if ( flow is Flow.Jump or Flow.Conditional )
				Include( block.Insts[^1].Imm );
			if ( flow is Flow.None or Flow.Conditional or Flow.Call )
				Include( block.End );
		}

		return blocks.ToArray();

		void Include( ulong address )
		{
			BasicBlock next = _code.Peek( address );
			if ( next == null || blocks.Count >= MaxBlocks || length + next.Insts.Length > MaxInstructions || blocks.Contains( next ) )
				return;

			length += next.Insts.Length;
			blocks.Add( next );
		}
	}
}
