namespace Emulotl.Gb;

public sealed class GbMixer
{
	public const int ChannelCount = 4;
	public const uint OneSample = 1 << 28;

	private const int ChannelStep = 0xFF0 / 0xF / 8;
	private const double DacSpeed = 20000.0 / GbAudio.SampleRate;
	private const int DacDelay = BandLimitedChannel.Width / 2;
	private const double HighPassBase = 0.999958;

	private readonly Gb _gb;
	private readonly BandLimitedChannel[] _channels = new BandLimitedChannel[ChannelCount];
	private readonly double[] _charge = new double[ChannelCount];
	private readonly byte[] _delayedGains = new byte[DacDelay * ChannelCount];
	private readonly bool[] _delayedConnections = new bool[DacDelay];
	private readonly double _highPassRate = Math.Pow( HighPassBase, Gb.ClockRate / (double)GbAudio.SampleRate );
	private int _delayPosition;
	private double _offsetLeft;
	private double _offsetRight;

	public GbMixer( Gb gb )
	{
		_gb = gb;
		for ( int i = 0; i < ChannelCount; i++ )
			_channels[i] = new BandLimitedChannel();
	}

	public void Reset()
	{
		foreach ( BandLimitedChannel channel in _channels )
			channel.Reset();
		Array.Clear( _charge );
		Array.Clear( _delayedGains );
		Array.Clear( _delayedConnections );
		_delayPosition = 0;
		_offsetLeft = _offsetRight = 0;
	}

	public void Update( int channel, int level, uint fraction )
	{
		byte volumes = _gb.Io[Register.NR50];
		byte panning = _gb.Io[Register.NR51];
		int right = (panning & 1 << channel) != 0 ? (volumes & 7) + 1 : 0;
		int left = (panning & 0x10 << channel) != 0 ? (volumes >> 4 & 7) + 1 : 0;
		int amplitude = 0xF - level * 2;
		_channels[channel].Update( amplitude * left, amplitude * right, fraction );
	}

	public void ConnectDac( int channel ) => _charge[channel] = 1;

	public (short Left, short Right) Render( GbAudio audio )
	{
		int left = 0;
		int right = 0;
		bool isConnected = false;
		for ( int i = 0; i < ChannelCount; i++ )
		{
			bool isEnabled = audio.IsDacEnabled( i );
			isConnected |= isEnabled;
			(short channelLeft, short channelRight) = _channels[i].Read( Delay( i, ChargeDac( i, isEnabled ) ) );
			left += channelLeft;
			right += channelRight;
		}

		if ( !_gb.IsColor )
			DelayConnection( ref isConnected );
		return isConnected || _gb.IsColor ? HighPass( (short)left, (short)right ) : default;
	}

	private int ChargeDac( int channel, bool isEnabled )
	{
		double charge = _charge[channel] + (isEnabled ? DacSpeed : -DacSpeed);
		_charge[channel] = Math.Clamp( charge, 0, 1 );
		if ( charge < 0 )
			return 0;
		return charge > 1 ? ChannelStep : (int)(ChannelStep * (3 * charge * charge - 2 * charge * charge * charge));
	}

	private int Delay( int channel, int gain )
	{
		if ( _gb.IsColor )
			return gain;

		int slot = _delayPosition * ChannelCount + channel;
		int delayed = _delayedGains[slot];
		_delayedGains[slot] = (byte)gain;
		return delayed;
	}

	private void DelayConnection( ref bool isConnected )
	{
		(isConnected, _delayedConnections[_delayPosition]) = (_delayedConnections[_delayPosition], isConnected);
		_delayPosition = (_delayPosition + 1) % DacDelay;
	}

	private (short Left, short Right) HighPass( short left, short right )
	{
		(short Left, short Right) output = ((short)(left - (short)_offsetLeft), (short)(right - (short)_offsetRight));
		_offsetLeft = left - (left - _offsetLeft) * _highPassRate;
		_offsetRight = right - (right - _offsetRight) * _highPassRate;
		return output;
	}
}
