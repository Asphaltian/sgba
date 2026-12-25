namespace Emulotl.Switch;

public static class Vp9Layout
{
	public static class Probability
	{
		public const int KeyMode = 0;
		public const int KeyModeLast = 800;
		public const int SegmentTree = 903;
		public const int SegmentPrediction = 910;
		public const int KeyChromaMode = 928;
		public const int KeyChromaModeLast = 1008;
		public const int VectorMode = 1024;
		public const int Inter = 1052;
		public const int ChromaMode = 1056;
		public const int SmallTransform = 1136;
		public const int MediumTransform = 1138;
		public const int LargeTransform = 1142;
		public const int ModeLast = 1148;
		public const int Mode = 1152;
		public const int KeyPartition = 1184;
		public const int Partition = 1248;
		public const int ChromaModeLast = 1312;
		public const int Filter = 1322;
		public const int Compound = 1330;
		public const int Skip = 1335;
		public const int Joint = 1339;
		public const int Sign = 1342;
		public const int FirstClass = 1344;
		public const int Fraction = 1346;
		public const int FirstClassPrecision = 1352;
		public const int Precision = 1354;
		public const int Class = 1356;
		public const int FirstClassFraction = 1376;
		public const int Bit = 1388;
		public const int SingleReference = 1408;
		public const int CompoundReference = 1418;
		public const int Coefficient = 1440;
		public const int Size = 3744;
	}

	public static class Count
	{
		public const int VectorMode = 0;
		public const int Mode = 42;
		public const int ChromaMode = 82;
		public const int Partition = 182;
		public const int Filter = 246;
		public const int Inter = 258;
		public const int Compound = 266;
		public const int SingleReference = 276;
		public const int CompoundReference = 296;
		public const int LargeTransform = 306;
		public const int MediumTransform = 314;
		public const int SmallTransform = 320;
		public const int Skip = 324;
		public const int Joint = 330;
		public const int Sign = 334;
		public const int Class = 338;
		public const int FirstClass = 360;
		public const int Bit = 364;
		public const int FirstClassFraction = 404;
		public const int Fraction = 420;
		public const int FirstClassPrecision = 428;
		public const int Precision = 432;
		public const int Coefficient = 436;
		public const int Branch = 2740;
		public const int Size = 3316;
	}
}
