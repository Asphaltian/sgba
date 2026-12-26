using System.IO;
using System.Text;

namespace Emulotl.Nds;

public sealed partial class NDS
{
	public const uint StateMagic = 0x5344534E;
	public const int StateSlotCount = 4;

	private const int StateCapacity = 12 * 1024 * 1024;
	private const int ScreenshotSize = NdsConstants.ScreenWidth * NdsConstants.ScreenHeight * 4;

	private Savestate _state;

	public void SaveState( Stream target, byte[] screenshot )
	{
		_state ??= new Savestate( StateCapacity );
		_state.Begin();
		DoSavestate( _state );

		using BinaryWriter writer = new( target, Encoding.UTF8, leaveOpen: true );
		SuspendPoint.WriteHeader( writer, StateMagic, screenshot, ScreenshotSize );
		writer.Write( _state.Finish() );
	}

	public void LoadState( byte[] data )
	{
		int start = SuspendPoint.ReadHeader( data, StateMagic, ScreenshotSize );
		DoSavestate( new Savestate( data.AsSpan( start ).ToArray() ) );
	}

	private void DoSavestate( Savestate file )
	{
		file.Section( "NDSG" );

		uint gameCode = CartSlot.Cart.GameCode;
		file.Var( ref gameCode );
		if ( gameCode != CartSlot.Cart.GameCode )
			throw new InvalidOperationException( "The suspend point belongs to a different game." );

		file.VarArray( MainRAM );
		file.VarArray( SharedWRAM );
		file.VarArray( ARM7WRAM );
		file.VarArray( ExMemCnt );
		file.Var( ref WifiWaitCnt );

		file.VarArray( IME );
		file.VarArray( IE );
		file.VarArray( IF );

		file.Var( ref PostFlag9 );
		file.Var( ref PostFlag7 );
		file.Var( ref PowerControl9 );
		file.Var( ref PowerControl7 );
		file.Var( ref ARM7BIOSProt );

		file.Var( ref IPCSync9 );
		file.Var( ref IPCSync7 );
		file.Var( ref IPCFIFOCnt9 );
		file.Var( ref IPCFIFOCnt7 );
		IPCFIFO9.DoSavestate( file, DoSavestateWord );
		IPCFIFO7.DoSavestate( file, DoSavestateWord );

		file.Var( ref DivCnt );
		file.VarArray( DivNumerator );
		file.VarArray( DivDenominator );
		file.VarArray( DivQuotient );
		file.VarArray( DivRemainder );
		file.Var( ref SqrtCnt );
		file.VarArray( SqrtVal );
		file.Var( ref SqrtRes );

		file.Var( ref CPUStop );

		for ( int i = 0; i < Timers.Length; i++ )
		{
			ref Timer timer = ref Timers[i];
			file.Var( ref timer.Reload );
			file.Var( ref timer.Cnt );
			file.Var( ref timer.Counter );
			file.Var( ref timer.CycleShift );
		}
		file.VarArray( TimerCheckMask );
		file.VarArray( TimerTimestamp );
		file.VarArray( DMA9Fill );

		for ( int i = 0; i < _schedList.Length; i++ )
		{
			ref SchedEvent evt = ref _schedList[i];
			file.Var( ref evt.Timestamp );
			file.Var( ref evt.FuncID );
			file.Var( ref evt.Param );
		}
		file.Var( ref _schedMask );
		file.Var( ref ARM9Timestamp );
		file.Var( ref ARM9Target );
		file.Var( ref ARM7Timestamp );
		file.Var( ref ARM7Target );

		long sysTimestamp = SysTimestamp;
		file.Var( ref sysTimestamp );
		SysTimestamp = sysTimestamp;

		file.VarArray( KeyCnt );
		file.Var( ref RCnt );

		byte wramCnt = WRAMCnt;
		file.Var( ref wramCnt );

		bool running = Running;
		file.Var( ref running );
		Running = running;

		if ( !file.Saving )
		{
			WRAMCnt = (byte)~wramCnt;
			MapSharedWRAM( wramCnt );

			InitTimings();
			SetGBASlotTimings();
			UpdateWifiTimings();
		}

		foreach ( DMA dma in DMAs )
			dma.DoSavestate( file );

		ARM9.DoSavestate( file );
		ARM7.DoSavestate( file );

		CartSlot.DoSavestate( file );
		GPU.DoSavestate( file );
		SPU.DoSavestate( file );
		DoSavestateSpi( file );
		DoSavestateRtc( file );
		Wifi.DoSavestate( file );
		if ( file.IsAtLeast( 1 ) )
		{
			Mic.DoSavestate( file );
			GBACartSlot.DoSavestate( file );
		}
		else
		{
			Mic.Reset();
			GBACartSlot.Reset();
		}

		if ( file.Saving )
			return;

		GPU.SetPowerCnt( PowerControl9 );
		SPU.SetPowerCnt( (uint)(PowerControl7 & 0x0001) );
		Wifi.SetPowerCnt( (uint)(PowerControl7 & 0x0002) );

		UpdateIRQ( 0 );
		UpdateIRQ( 1 );

		JIT.Reset();
		Renderer.Start3DRendering();
		Renderer.DrawSprites( 0 );
	}

	private static void DoSavestateWord( Savestate file, ref uint word ) => file.Var( ref word );
}
