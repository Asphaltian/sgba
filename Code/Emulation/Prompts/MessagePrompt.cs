namespace Emulotl;

public sealed class MessagePrompt : SystemPrompt
{
	public string Title { get; init; }
	public string Code { get; init; }
	public string Message { get; init; }
	public string[] Choices { get; init; } = ["#prompt.ok"];
	public int BackChoice { get; init; }
	public int Choice { get; private set; }

	public void Answer( int choice )
	{
		Choice = choice;
		Close();
	}
}
