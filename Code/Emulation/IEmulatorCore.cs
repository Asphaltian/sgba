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
	void SetLanguage( string language ) { }
	void SetHandheld( bool isHandheld ) { }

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

	ICheatDevice Cheats => null;

	IMemoryBus Memory => null;

	MicrophoneInput Microphone => null;

	MainThreadQueue MainThread => null;

	void SaveState( Stream target, byte[] screenshot );

	byte[] SaveState( byte[] screenshot )
	{
		using MemoryStream state = new();
		SaveState( state, screenshot );
		return state.ToArray();
	}

	void LoadState( byte[] data );
}
