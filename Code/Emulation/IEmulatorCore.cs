using System.IO;

namespace Emulotl;

public interface IEmulatorCore
{
	SystemProfile Profile { get; }

	void LoadRom( byte[] romData );

	void LoadRom( Stream rom )
	{
		byte[] romData = new byte[rom.Length];
		rom.ReadExactly( romData );
		LoadRom( romData );
	}

	void SetPlayerName( string name ) { }

	void SetFileName( string name ) { }

	void Reset();

	void RunFrame();

	bool StepFrame();

	void SetButtons( int player, ulong pressedMask );

	void SetSticks( StickState left, StickState right ) { }

	void SetTouch( bool down, int x, int y ) { }

	void SetMotion( MotionState motion ) { }

	Vector2 Rumble => default;

	bool HasExited => false;

	SystemPrompt Prompt => null;

	void Stop() { }

	IReadOnlyList<IVideoOutput> Screens { get; }

	IAudioOutput Audio { get; }

	ISaveData SaveData { get; }

	MicrophoneInput Microphone => null;

	MainThreadQueue MainThread => null;

	byte[] SaveState( byte[] screenshot );

	void LoadState( byte[] data );
}
