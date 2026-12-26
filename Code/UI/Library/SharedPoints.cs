using Sandbox.Modals;
using System.Threading.Tasks;

namespace Emulotl;

public static class SharedPoints
{
	private const string Type = "suspend";
	private const string PointFile = "point.bin";
	private const string GameKey = "game";
	private const int PictureScale = 3;

	public static async Task ShareAsync( GameEntry game, byte[] point, Texture picture )
	{
		if ( await GameHasher.ComputeAsync( game ) is not { } hashes )
			return;

		foreach ( Storage.Entry earlier in Storage.GetAll( Type ) )
			earlier.Delete();

		Storage.Entry entry = Storage.CreateEntry( Type );
		entry.Files.WriteAllBytes( PointFile, point );
		if ( picture != null )
			entry.SetThumbnail( picture.GetBitmap( 0 ).Resize( picture.Width * PictureScale, picture.Height * PictureScale, smooth: false ) );
		entry.Publish( new WorkshopPublishOptions
		{
			Title = game.DisplayTitle,
			Tags = [game.SystemId],
			KeyValues = new() { [GameKey] = hashes.Sha1 },
		} );
	}

	public static async Task<List<Storage.QueryItem>> FindAsync( GameEntry game )
	{
		if ( await GameHasher.ComputeAsync( game ) is not { } hashes )
			return null;

		Storage.QueryResult result = await new Storage.Query
		{
			TagsRequired = [Type, game.SystemId],
			KeyValues = new() { [GameKey] = hashes.Sha1 },
		}.RunAll();
		return result.Failed ? null : result.Items;
	}

	public static async Task<byte[]> DownloadAsync( Storage.QueryItem item )
	{
		Storage.Entry entry = await item.Install();
		return entry?.Files.FileExists( PointFile ) == true ? entry.Files.ReadAllBytes( PointFile ).ToArray() : null;
	}
}
