namespace Emulotl.Switch;

public sealed class FeedbackLayout( int id, uint[] words )
{
	public const int StreamCount = 4;
	public const int WordCount = StreamCount * StreamWords;

	private const int EnabledBuffers = 0xE0;
	private const int BufferStep = 8;
	private const int Streams = 0x1C0;
	private const int StreamStep = 4;
	private const int Attributes = 0xA00;
	private const int AttributeWords = 32;
	private const int StreamWords = AttributeWords + 2;
	private const byte Skipped = 0xFF;

	public int Id => id;
	public uint[] Words => words;

	public static void Read( uint[] registers, Span<uint> words )
	{
		words.Clear();
		for ( int i = 0; i < StreamCount; i++ )
		{
			if ( registers[EnabledBuffers + i * BufferStep] == 0 )
				continue;

			Span<uint> stream = words.Slice( i * StreamWords, StreamWords );
			int count = (int)Math.Min( registers[Streams + i * StreamStep + 1], AttributeWords * 4 );
			stream[0] = registers[Streams + i * StreamStep + 2];
			stream[1] = (uint)count;
			registers.AsSpan( Attributes + i * AttributeWords, count + 3 >> 2 ).CopyTo( stream[2..] );
		}
	}

	public int GetStride( int stream ) => (int)words[stream * StreamWords] >> 2;

	public IEnumerable<(int Place, int Attribute)> GetOutputs( int stream )
	{
		int start = stream * StreamWords;
		for ( int i = 0; i < words[start + 1]; i++ )
		{
			byte attribute = (byte)(words[start + 2 + i / 4] >> i % 4 * 8);
			if ( attribute != Skipped )
				yield return (i, attribute * 4);
		}
	}
}
