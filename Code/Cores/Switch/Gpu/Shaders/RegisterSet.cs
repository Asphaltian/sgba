namespace Emulotl.Switch;

public struct RegisterSet : IEquatable<RegisterSet>
{
	private UInt128 _low;
	private UInt128 _high;

	public readonly bool Has( int register ) => ((register < 128 ? _low : _high) >> (register & 127) & 1) != 0;

	public void Add( int register )
	{
		if ( register < 128 )
			_low |= UInt128.One << register;
		else
			_high |= UInt128.One << register - 128;
	}

	public void Add( in RegisterSet other )
	{
		_low |= other._low;
		_high |= other._high;
	}

	public readonly RegisterSet Without( in RegisterSet other ) => new() { _low = _low & ~other._low, _high = _high & ~other._high };

	public readonly bool Equals( RegisterSet other ) => _low == other._low && _high == other._high;

	public override readonly bool Equals( object other ) => other is RegisterSet set && Equals( set );

	public override readonly int GetHashCode() => HashCode.Combine( _low, _high );
}
