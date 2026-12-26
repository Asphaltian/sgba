using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace Emulotl;

public enum ThumbType
{
	BoxArt,
	Snap,
	Title
}

public static class Thumbnails
{
	private const string CacheRoot = "thumbnails";
	private const int SnapQuality = 90;
	private const string BaseUrl = "https://raw.githubusercontent.com/libretro-thumbnails/";
	private const int MaxLinkDepth = 4;
	private const int MaxLinkLength = 512;

	private const int MaxTextures = 96;
	private const float RetrySeconds = 60f;

	private sealed class Entry
	{
		public Texture Texture;
		public bool Loading;
		public bool Missing;
		public float LastUsed;
		public float RetryAt;
	}

	private static Dictionary<(string Path, ThumbType Type), Entry> _entries = [];

	public static Texture Get( GameEntry game, ThumbType type, out bool loading )
	{
		loading = false;
		if ( game is null )
			return null;

		var key = (game.Path, type);
		if ( !_entries.TryGetValue( key, out Entry entry ) )
			_entries[key] = entry = new Entry();

		entry.LastUsed = RealTime.Now;
		if ( entry.Texture.IsValid() )
			return entry.Texture;

		if ( !entry.Loading && !entry.Missing && RealTime.Now >= entry.RetryAt )
			_ = LoadAsync( entry, game, type );

		loading = entry.Loading;
		return null;
	}

	private static async Task LoadAsync( Entry entry, GameEntry game, ThumbType type )
	{
		entry.Loading = true;
		try
		{
			string platform = SystemRegistry.ById( game.SystemId ).LibretroPlatform;
			if ( platform == null )
			{
				byte[] image = ReadOwnImage( game, type );
				entry.Texture = image == null ? null : (await GameTask.RunInThreadAsync( () => Bitmap.CreateFromBytes( image ) ))?.ToTexture();
				entry.Missing = entry.Texture is null;
				Trim();
				return;
			}

			string directory = DirectoryOf( type );
			string path = $"{CacheRoot}/{platform}/{directory}/{game.NoIntroName}.png";

			bool bundled = FileSystem.Mounted.FileExists( path );
			if ( !bundled && !FileSystem.Data.FileExists( path ) && !await DownloadAsync( entry, game, platform, directory, path ) )
				return;

			entry.Texture = await Texture.LoadFromFileSystemAsync( path, bundled ? FileSystem.Mounted : FileSystem.Data );
			entry.Missing = entry.Texture is null;
			Trim();
		}
		catch ( Exception ex )
		{
			Log.Warning( $"[Emulotl] {DirectoryOf( type )} for {game.DisplayTitle} failed: {ex.Message}" );
		}
		finally
		{
			entry.Loading = false;
			entry.RetryAt = RealTime.Now + RetrySeconds;
		}
	}

	private static byte[] ReadOwnImage( GameEntry game, ThumbType type ) => type switch
	{
		ThumbType.BoxArt => game.Assets?.Icon,
		ThumbType.Snap when FileSystem.Data.FileExists( SnapPathOf( game ) ) => FileSystem.Data.ReadAllBytes( SnapPathOf( game ) ).ToArray(),
		_ => null
	};

	private static string SnapPathOf( GameEntry game ) => $"{CacheRoot}/{game.SystemId}/{DirectoryOf( ThumbType.Snap )}/{game.NoIntroName}.jpg";

	public static void KeepSnap( GameEntry game, IVideoOutput screen )
	{
		if ( SystemRegistry.ById( game.SystemId ).LibretroPlatform != null )
			return;

		int width = screen.Width;
		int height = screen.Height;
		screen.CaptureScreenshotAsync( pixels => _ = StoreSnapAsync( game, pixels, width, height ) );
	}

	private static async Task StoreSnapAsync( GameEntry game, byte[] pixels, int width, int height )
	{
		if ( pixels == null )
			return;

		await GameTask.RunInThreadAsync( () =>
		{
			FileSystem.Data.CreateDirectory( $"{CacheRoot}/{game.SystemId}/{DirectoryOf( ThumbType.Snap )}" );
			FileSystem.Data.WriteAllBytes( SnapPathOf( game ), EncodeSnap( pixels, width, height ) );
		} );
		await GameTask.MainThread();
		_entries.Remove( (game.Path, ThumbType.Snap) );
	}

	private static byte[] EncodeSnap( byte[] pixels, int width, int height )
	{
		Color[] colors = new Color[width * height];
		for ( int i = 0; i < colors.Length; i++ )
			colors[i] = new Color32( pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2] );

		using Bitmap picture = new( width, height );
		picture.SetPixels( colors );
		return picture.ToJpg( SnapQuality );
	}

	private static void Trim()
	{
		while ( true )
		{
			int count = 0;
			Entry oldest = null;
			foreach ( Entry entry in _entries.Values )
			{
				if ( entry.Texture is null )
					continue;

				count++;
				if ( oldest is null || entry.LastUsed < oldest.LastUsed )
					oldest = entry;
			}

			if ( count <= MaxTextures )
				return;

			oldest.Texture.Dispose();
			oldest.Texture = null;
			oldest.RetryAt = 0f;
		}
	}

	private static string RepositoryOf( string platform ) => platform.Replace( ' ', '_' );

	private static async Task<bool> DownloadAsync( Entry entry, GameEntry game, string platform, string directory, string path )
	{
		IndexSource source = new( $"libretro-thumbnails/{RepositoryOf( platform )}", directory, ".png", $"{CacheRoot}/index/{platform}/{directory}.txt" );
		var index = await LibretroIndex.GetAsync( source );
		if ( index == null )
			return false;

		string name = index.Find( game );
		byte[] image = name == null ? null : await RequestImageAsync( platform, directory, name );
		if ( name != null && image == null && index.FromCache )
		{
			index = await LibretroIndex.RefreshAsync( source, index );
			if ( index == null || index.FromCache )
				return false;

			name = index.Find( game );
			image = name == null ? null : await RequestImageAsync( platform, directory, name );
		}

		if ( image == null )
		{
			entry.Missing = true;
			return false;
		}

		FileSystem.Data.CreateDirectory( $"{CacheRoot}/{platform}/{directory}" );
		FileSystem.Data.WriteAllBytes( path, image );
		return true;
	}

	private static async Task<byte[]> RequestImageAsync( string platform, string directory, string name )
	{
		string file = name + ".png";
		for ( int depth = 0; depth < MaxLinkDepth; depth++ )
		{
			using var response = await Http.RequestAsync( $"{BaseUrl}{RepositoryOf( platform )}/master/{directory}/{Uri.EscapeDataString( file )}" );
			if ( response.StatusCode == HttpStatusCode.NotFound )
				return null;

			response.EnsureSuccessStatusCode();
			byte[] body = await response.Content.ReadAsByteArrayAsync();
			if ( IsPng( body ) )
				return body;

			if ( body.Length is 0 or > MaxLinkLength )
				return null;

			file = Encoding.UTF8.GetString( body ).Trim();
		}

		return null;
	}

	private static string DirectoryOf( ThumbType type ) => type switch
	{
		ThumbType.Snap => "Named_Snaps",
		ThumbType.Title => "Named_Titles",
		_ => "Named_Boxarts"
	};

	private static bool IsPng( ReadOnlySpan<byte> bytes )
	{
		return bytes.StartsWith( (ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A] );
	}
}
