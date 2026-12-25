namespace Emulotl;

public enum KeyFunction
{
	Type,
	Shift,
	Symbols,
	Space,
	Erase,
	LineBreak,
	Submit,
}

public readonly record struct KeyboardKey( KeyFunction Function, char Letter, int Row, int Column, int Rows = 1, int Columns = 1 )
{
	public bool Covers( int row, int column ) => row >= Row && row < Row + Rows && column >= Column && column < Column + Columns;
}
