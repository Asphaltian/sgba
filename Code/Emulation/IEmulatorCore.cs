namespace Emulotl;

public interface IEmulatorCore
{
	SystemProfile Profile { get; }

	void LoadRom( byte[] romData );

	void Reset();

	void RunFrame();

	bool StepFrame();

	void SetButtons( int player, ulong pressedMask );

	void SetTouch( bool down, int x, int y ) { }

	void SetMotion( MotionState motion ) { }

	float Rumble => 0f;

	IReadOnlyList<IVideoOutput> Screens { get; }

	IAudioOutput Audio { get; }

	ISaveData SaveData { get; }

	MainThreadQueue MainThread => null;

	byte[] SaveState( byte[] screenshot );

	void LoadState( byte[] data );
}
