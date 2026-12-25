namespace Emulotl.Switch;

public interface IAudioSource
{
	void Mix( Span<int> target );
}
