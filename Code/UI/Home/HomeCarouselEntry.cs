namespace Emulotl;

public readonly record struct HomeCarouselEntry( GameEntry Game, int Index, int Offset )
{
	public bool IsViewMore => Game is null;
	public string Key => Game?.Path ?? "view-more";
}
