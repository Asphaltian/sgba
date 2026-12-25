namespace Emulotl;

public sealed partial class EmulatorComponent
{
	private const int MicrophoneChunk = 1024;

	private readonly PlayerVoice _voice = new();
	private MicrophoneInput _clientMicrophone;

	public bool IsMicrophoneOpen => OpenMicrophone != null;

	private MicrophoneInput OpenMicrophone
	{
		get
		{
			MicrophoneInput microphone = _linkedClient ? _clientMicrophone : LocalCore?.Microphone;
			return !_paused && microphone is { IsOpen: true } ? microphone : null;
		}
	}

	public void OnRemoteMicrophone( LinkMicrophonePacket packet )
	{
		if ( !_linkedClient || Profile.MicrophoneSampleRate == 0 )
			return;

		_clientMicrophone ??= new MicrophoneInput( Profile.MicrophoneSampleRate );
		if ( packet.IsOpen )
			_clientMicrophone.Open();
		else
			_clientMicrophone.Close();
	}

	public void OnRemoteMicrophone( int slot, LinkMicrophonePacket packet ) =>
		_linkSession?.Find( slot )?.Core.Microphone?.Write( packet.Samples );

	private void SendClientMicrophone( LinkedMode link )
	{
		if ( _clientMicrophone is not { IsOpen: true } )
			return;

		Span<short> samples = stackalloc short[MicrophoneChunk];
		int length = _clientMicrophone.Read( samples );
		if ( length > 0 )
			link.SendMicrophone( samples[..length].ToArray() );
	}

	private static void SendMicrophoneState( LinkedMode link, LinkedConsole console )
	{
		bool isOpen = console.Core.Microphone is { IsOpen: true };
		if ( isOpen == console.IsMicrophoneOpen )
			return;

		console.IsMicrophoneOpen = isOpen;
		link.SendMicrophoneState( console.Slot, isOpen );
	}
}
