namespace Emulotl;

public readonly record struct NavPart( string Name, bool Fills );

public readonly record struct NavItem( string Name, string Label, string Sound, NavPart[] Parts );
