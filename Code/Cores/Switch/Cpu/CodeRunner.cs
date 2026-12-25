using System.Runtime.CompilerServices;

namespace Emulotl.Switch;

public sealed class CodeRunner
{
	private const int MaxDepth = 64;
	private const long HotWindow = 240L * 17_000_000;
	private const int BusyFactor = 3;
	private const int HotSamples = 400;
	private const int JumpBits = 15;
	private const uint JumpHash = 0x9E3779B9;
	private const int RelinkMask = 31;

	private static readonly CallLink _unlinked = new() { Address = ulong.MaxValue };

	private readonly CallLink[] _jumps = new CallLink[1 << JumpBits];
	private readonly CodeCache _code;
	private CallLink[] _links = [];
	private bool _isUsed;

	public CodeRunner( CodeCache code )
	{
		_code = code;
		Array.Fill( _jumps, _unlinked );
	}

	public void Clear()
	{
		if ( !_isUsed )
			return;

		Array.Fill( _jumps, _unlinked );
		Array.Fill( _links, _unlinked );
		_isUsed = false;
	}

	public void Forget( Region region )
	{
		if ( !_isUsed )
			return;

		Forget( _jumps, region );
		Forget( _links, region );
	}

	private static void Forget( CallLink[] links, Region region )
	{
		foreach ( ref CallLink link in links.AsSpan() )
		{
			if ( ReferenceEquals( link.Enter, region.Enter ) )
				link = _unlinked;
		}
	}

	public void Run( ArmThread t )
	{
		Attach( t );
		t.Depth = 0;
		t.Interrupted = null;
		RunUntil( t, ulong.MaxValue );
		if ( t.Interrupted is { } region && ++region.Samples == HotSamples && !region.IsHot )
			_code.Recompiler.Improve( region );
	}

	private void Attach( ArmThread t )
	{
		int known = _links.Length;
		if ( known < _code.LinkCount )
		{
			Array.Resize( ref _links, _code.LinkCount * 2 );
			Array.Fill( _links, _unlinked, known, _links.Length - known );
		}

		_isUsed = true;
		t.Code = this;
		t.Links = _links;
		t.Shared = _code.Shared;
	}

	[MethodImpl( MethodImplOptions.NoInlining )]
	public static bool Call( ArmThread t, ulong back, int index ) => CallInline( t, back, index );

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	public static bool CallInline( ArmThread t, ulong back, int index )
	{
		t.X[ArmThread.LR] = back;
		ref CallLink link = ref t.Links[index];
		if ( link.Address != t.PC || t.Left <= 0 || t.Depth >= MaxDepth )
			return t.Code.CallUnlinked( t, back, ref link );

		t.Depth++;
		link.Enter( t, link.Entry );
		t.Depth--;
		return t.PC == back && t.Left > 0 || t.Code.CallUnlinked( t, back, ref link );
	}

	[MethodImpl( MethodImplOptions.NoInlining )]
	private bool CallUnlinked( ArmThread t, ulong back, ref CallLink link )
	{
		if ( t.Left <= 0 || t.Depth >= MaxDepth || t.PendingCall >= 0 || t.CodeWritten != ulong.MaxValue )
			return false;

		ref CallLink jump = ref GetJump( t.PC );
		t.Depth++;
		if ( jump.Address == t.PC )
		{
			if ( link.Address == ulong.MaxValue || (t.Left & RelinkMask) == 0 )
				link = jump;
			jump.Enter( t, jump.Entry );
		}

		RunUntil( t, back );
		t.Depth--;
		return t.PC == back && t.Left > 0 && t.PendingCall < 0 && t.CodeWritten == ulong.MaxValue;
	}

	[MethodImpl( MethodImplOptions.AggressiveInlining )]
	private ref CallLink GetJump( ulong address ) => ref _jumps[(int)((uint)(address >> 2) * JumpHash >> 32 - JumpBits)];

	private void RunUntil( ArmThread t, ulong back )
	{
		while ( t.PC != back && t.Left > 0 && t.PendingCall < 0 && t.CodeWritten == ulong.MaxValue )
		{
			ref CallLink jump = ref GetJump( t.PC );
			if ( jump.Address == t.PC )
				jump.Enter( t, jump.Entry );
			else
				Find( t, ref jump );
		}
	}

	private void Find( ArmThread t, ref CallLink jump )
	{
		BasicBlock block = _code.Get( t.PC );
		if ( block.Region == null )
		{
			Count( t, block );
			Interpret( t, block );
			return;
		}

		jump = new CallLink { Address = block.Start, Enter = block.Region.Enter, Entry = block.Entry };
	}

	private void Count( ArmThread t, BasicBlock block )
	{
		if ( ++block.Hits < _code.HotLimit || block.IsRequested )
			return;
		if ( _code.Recompiler.IsBusy && block.Hits < _code.HotLimit * BusyFactor )
			return;

		long now = t.Time;
		if ( now - block.Since < HotWindow )
		{
			block.IsRequested = true;
			_code.Recompiler.Submit( block );
			Attach( t );
			return;
		}

		block.Since = now;
		block.Hits = 0;
	}

	private static void Interpret( ArmThread t, BasicBlock block )
	{
		Inst[] insts = block.Insts;
		t.PC = block.End;
		t.Left -= insts.Length;
		for ( int i = 0; i < insts.Length; i++ )
			insts[i].Op.Run( t, ref insts[i] );
	}
}
