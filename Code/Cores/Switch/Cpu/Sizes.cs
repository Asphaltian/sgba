namespace Emulotl.Switch;

public static class Sizes
{
	private static readonly Type[] _types =
	[
		typeof( Size1 ), typeof( Size2 ), typeof( Size3 ), typeof( Size4 ), typeof( Size5 ), typeof( Size6 ), typeof( Size7 ), typeof( Size8 ),
		typeof( Size9 ), typeof( Size10 ), typeof( Size11 ), typeof( Size12 ), typeof( Size13 ), typeof( Size14 ), typeof( Size15 ), typeof( Size16 ),
		typeof( Size17 ), typeof( Size18 ), typeof( Size19 ), typeof( Size20 ), typeof( Size21 ), typeof( Size22 ), typeof( Size23 ), typeof( Size24 ),
		typeof( Size25 ), typeof( Size26 ), typeof( Size27 ), typeof( Size28 ), typeof( Size29 ), typeof( Size30 ), typeof( Size31 ), typeof( Size32 ),
		typeof( Size33 ), typeof( Size34 ), typeof( Size35 ), typeof( Size36 ), typeof( Size37 ), typeof( Size38 ), typeof( Size39 ), typeof( Size40 ),
		typeof( Size41 ), typeof( Size42 ), typeof( Size43 ), typeof( Size44 ), typeof( Size45 ), typeof( Size46 ), typeof( Size47 ), typeof( Size48 ),
		typeof( Size49 ), typeof( Size50 ), typeof( Size51 ), typeof( Size52 ), typeof( Size53 ), typeof( Size54 ), typeof( Size55 ), typeof( Size56 ),
		typeof( Size57 ), typeof( Size58 ), typeof( Size59 ), typeof( Size60 ), typeof( Size61 ), typeof( Size62 ), typeof( Size63 ), typeof( Size64 ),
		typeof( Size65 ), typeof( Size66 ), typeof( Size67 ), typeof( Size68 ), typeof( Size69 ), typeof( Size70 ), typeof( Size71 ), typeof( Size72 ),
		typeof( Size73 ), typeof( Size74 ), typeof( Size75 ), typeof( Size76 ), typeof( Size77 ), typeof( Size78 ), typeof( Size79 ), typeof( Size80 ),
		typeof( Size81 ), typeof( Size82 ), typeof( Size83 ), typeof( Size84 ), typeof( Size85 ), typeof( Size86 ), typeof( Size87 ), typeof( Size88 ),
		typeof( Size89 ), typeof( Size90 ), typeof( Size91 ), typeof( Size92 ), typeof( Size93 ), typeof( Size94 ), typeof( Size95 ), typeof( Size96 ),
		typeof( Size97 ), typeof( Size98 ), typeof( Size99 ), typeof( Size100 ), typeof( Size101 ), typeof( Size102 ), typeof( Size103 ), typeof( Size104 ),
		typeof( Size105 ), typeof( Size106 ), typeof( Size107 ), typeof( Size108 ), typeof( Size109 ), typeof( Size110 ), typeof( Size111 ), typeof( Size112 ),
		typeof( Size113 ), typeof( Size114 ), typeof( Size115 ), typeof( Size116 ), typeof( Size117 ), typeof( Size118 ), typeof( Size119 ), typeof( Size120 ),
		typeof( Size121 ), typeof( Size122 ), typeof( Size123 ), typeof( Size124 ), typeof( Size125 ), typeof( Size126 ), typeof( Size127 ), typeof( Size128 ),
		typeof( Size129 ), typeof( Size130 ), typeof( Size131 ), typeof( Size132 ), typeof( Size133 ), typeof( Size134 ), typeof( Size135 ), typeof( Size136 ),
		typeof( Size137 ), typeof( Size138 ), typeof( Size139 ), typeof( Size140 ), typeof( Size141 ), typeof( Size142 ), typeof( Size143 ), typeof( Size144 ),
		typeof( Size145 ), typeof( Size146 ), typeof( Size147 ), typeof( Size148 ), typeof( Size149 ), typeof( Size150 ), typeof( Size151 ), typeof( Size152 ),
		typeof( Size153 ), typeof( Size154 ), typeof( Size155 ), typeof( Size156 ), typeof( Size157 ), typeof( Size158 ), typeof( Size159 ), typeof( Size160 ),
		typeof( Size161 ), typeof( Size162 ), typeof( Size163 ), typeof( Size164 ), typeof( Size165 ), typeof( Size166 ), typeof( Size167 ), typeof( Size168 ),
		typeof( Size169 ), typeof( Size170 ), typeof( Size171 ), typeof( Size172 ), typeof( Size173 ), typeof( Size174 ), typeof( Size175 ), typeof( Size176 ),
		typeof( Size177 ), typeof( Size178 ), typeof( Size179 ), typeof( Size180 ), typeof( Size181 ), typeof( Size182 ), typeof( Size183 ), typeof( Size184 ),
		typeof( Size185 ), typeof( Size186 ), typeof( Size187 ), typeof( Size188 ), typeof( Size189 ), typeof( Size190 ), typeof( Size191 ), typeof( Size192 ),
		typeof( Size193 ), typeof( Size194 ), typeof( Size195 ), typeof( Size196 ), typeof( Size197 ), typeof( Size198 ), typeof( Size199 ), typeof( Size200 ),
		typeof( Size201 ), typeof( Size202 ), typeof( Size203 ), typeof( Size204 ), typeof( Size205 ), typeof( Size206 ), typeof( Size207 ), typeof( Size208 ),
		typeof( Size209 ), typeof( Size210 ), typeof( Size211 ), typeof( Size212 ), typeof( Size213 ), typeof( Size214 ), typeof( Size215 ), typeof( Size216 ),
		typeof( Size217 ), typeof( Size218 ), typeof( Size219 ), typeof( Size220 ), typeof( Size221 ), typeof( Size222 ), typeof( Size223 ), typeof( Size224 ),
		typeof( Size225 ), typeof( Size226 ), typeof( Size227 ), typeof( Size228 ), typeof( Size229 ), typeof( Size230 ), typeof( Size231 ), typeof( Size232 ),
		typeof( Size233 ), typeof( Size234 ), typeof( Size235 ), typeof( Size236 ), typeof( Size237 ), typeof( Size238 ), typeof( Size239 ), typeof( Size240 ),
		typeof( Size241 ), typeof( Size242 ), typeof( Size243 ), typeof( Size244 ), typeof( Size245 ), typeof( Size246 ), typeof( Size247 ), typeof( Size248 ),
		typeof( Size249 ), typeof( Size250 ), typeof( Size251 ), typeof( Size252 ), typeof( Size253 ), typeof( Size254 ), typeof( Size255 ), typeof( Size256 ),
	];

	public static Type Get( int size ) => _types[size - 1];
}

public struct Size1 { }
public struct Size2 { public Size1 First, Second; }
public struct Size3 { public Size1 First, Second; public Size1 Third; }
public struct Size4 { public Size2 First, Second; }
public struct Size5 { public Size2 First, Second; public Size1 Third; }
public struct Size6 { public Size3 First, Second; }
public struct Size7 { public Size3 First, Second; public Size1 Third; }
public struct Size8 { public Size4 First, Second; }
public struct Size9 { public Size4 First, Second; public Size1 Third; }
public struct Size10 { public Size5 First, Second; }
public struct Size11 { public Size5 First, Second; public Size1 Third; }
public struct Size12 { public Size6 First, Second; }
public struct Size13 { public Size6 First, Second; public Size1 Third; }
public struct Size14 { public Size7 First, Second; }
public struct Size15 { public Size7 First, Second; public Size1 Third; }
public struct Size16 { public Size8 First, Second; }
public struct Size17 { public Size8 First, Second; public Size1 Third; }
public struct Size18 { public Size9 First, Second; }
public struct Size19 { public Size9 First, Second; public Size1 Third; }
public struct Size20 { public Size10 First, Second; }
public struct Size21 { public Size10 First, Second; public Size1 Third; }
public struct Size22 { public Size11 First, Second; }
public struct Size23 { public Size11 First, Second; public Size1 Third; }
public struct Size24 { public Size12 First, Second; }
public struct Size25 { public Size12 First, Second; public Size1 Third; }
public struct Size26 { public Size13 First, Second; }
public struct Size27 { public Size13 First, Second; public Size1 Third; }
public struct Size28 { public Size14 First, Second; }
public struct Size29 { public Size14 First, Second; public Size1 Third; }
public struct Size30 { public Size15 First, Second; }
public struct Size31 { public Size15 First, Second; public Size1 Third; }
public struct Size32 { public Size16 First, Second; }
public struct Size33 { public Size16 First, Second; public Size1 Third; }
public struct Size34 { public Size17 First, Second; }
public struct Size35 { public Size17 First, Second; public Size1 Third; }
public struct Size36 { public Size18 First, Second; }
public struct Size37 { public Size18 First, Second; public Size1 Third; }
public struct Size38 { public Size19 First, Second; }
public struct Size39 { public Size19 First, Second; public Size1 Third; }
public struct Size40 { public Size20 First, Second; }
public struct Size41 { public Size20 First, Second; public Size1 Third; }
public struct Size42 { public Size21 First, Second; }
public struct Size43 { public Size21 First, Second; public Size1 Third; }
public struct Size44 { public Size22 First, Second; }
public struct Size45 { public Size22 First, Second; public Size1 Third; }
public struct Size46 { public Size23 First, Second; }
public struct Size47 { public Size23 First, Second; public Size1 Third; }
public struct Size48 { public Size24 First, Second; }
public struct Size49 { public Size24 First, Second; public Size1 Third; }
public struct Size50 { public Size25 First, Second; }
public struct Size51 { public Size25 First, Second; public Size1 Third; }
public struct Size52 { public Size26 First, Second; }
public struct Size53 { public Size26 First, Second; public Size1 Third; }
public struct Size54 { public Size27 First, Second; }
public struct Size55 { public Size27 First, Second; public Size1 Third; }
public struct Size56 { public Size28 First, Second; }
public struct Size57 { public Size28 First, Second; public Size1 Third; }
public struct Size58 { public Size29 First, Second; }
public struct Size59 { public Size29 First, Second; public Size1 Third; }
public struct Size60 { public Size30 First, Second; }
public struct Size61 { public Size30 First, Second; public Size1 Third; }
public struct Size62 { public Size31 First, Second; }
public struct Size63 { public Size31 First, Second; public Size1 Third; }
public struct Size64 { public Size32 First, Second; }
public struct Size65 { public Size32 First, Second; public Size1 Third; }
public struct Size66 { public Size33 First, Second; }
public struct Size67 { public Size33 First, Second; public Size1 Third; }
public struct Size68 { public Size34 First, Second; }
public struct Size69 { public Size34 First, Second; public Size1 Third; }
public struct Size70 { public Size35 First, Second; }
public struct Size71 { public Size35 First, Second; public Size1 Third; }
public struct Size72 { public Size36 First, Second; }
public struct Size73 { public Size36 First, Second; public Size1 Third; }
public struct Size74 { public Size37 First, Second; }
public struct Size75 { public Size37 First, Second; public Size1 Third; }
public struct Size76 { public Size38 First, Second; }
public struct Size77 { public Size38 First, Second; public Size1 Third; }
public struct Size78 { public Size39 First, Second; }
public struct Size79 { public Size39 First, Second; public Size1 Third; }
public struct Size80 { public Size40 First, Second; }
public struct Size81 { public Size40 First, Second; public Size1 Third; }
public struct Size82 { public Size41 First, Second; }
public struct Size83 { public Size41 First, Second; public Size1 Third; }
public struct Size84 { public Size42 First, Second; }
public struct Size85 { public Size42 First, Second; public Size1 Third; }
public struct Size86 { public Size43 First, Second; }
public struct Size87 { public Size43 First, Second; public Size1 Third; }
public struct Size88 { public Size44 First, Second; }
public struct Size89 { public Size44 First, Second; public Size1 Third; }
public struct Size90 { public Size45 First, Second; }
public struct Size91 { public Size45 First, Second; public Size1 Third; }
public struct Size92 { public Size46 First, Second; }
public struct Size93 { public Size46 First, Second; public Size1 Third; }
public struct Size94 { public Size47 First, Second; }
public struct Size95 { public Size47 First, Second; public Size1 Third; }
public struct Size96 { public Size48 First, Second; }
public struct Size97 { public Size48 First, Second; public Size1 Third; }
public struct Size98 { public Size49 First, Second; }
public struct Size99 { public Size49 First, Second; public Size1 Third; }
public struct Size100 { public Size50 First, Second; }
public struct Size101 { public Size50 First, Second; public Size1 Third; }
public struct Size102 { public Size51 First, Second; }
public struct Size103 { public Size51 First, Second; public Size1 Third; }
public struct Size104 { public Size52 First, Second; }
public struct Size105 { public Size52 First, Second; public Size1 Third; }
public struct Size106 { public Size53 First, Second; }
public struct Size107 { public Size53 First, Second; public Size1 Third; }
public struct Size108 { public Size54 First, Second; }
public struct Size109 { public Size54 First, Second; public Size1 Third; }
public struct Size110 { public Size55 First, Second; }
public struct Size111 { public Size55 First, Second; public Size1 Third; }
public struct Size112 { public Size56 First, Second; }
public struct Size113 { public Size56 First, Second; public Size1 Third; }
public struct Size114 { public Size57 First, Second; }
public struct Size115 { public Size57 First, Second; public Size1 Third; }
public struct Size116 { public Size58 First, Second; }
public struct Size117 { public Size58 First, Second; public Size1 Third; }
public struct Size118 { public Size59 First, Second; }
public struct Size119 { public Size59 First, Second; public Size1 Third; }
public struct Size120 { public Size60 First, Second; }
public struct Size121 { public Size60 First, Second; public Size1 Third; }
public struct Size122 { public Size61 First, Second; }
public struct Size123 { public Size61 First, Second; public Size1 Third; }
public struct Size124 { public Size62 First, Second; }
public struct Size125 { public Size62 First, Second; public Size1 Third; }
public struct Size126 { public Size63 First, Second; }
public struct Size127 { public Size63 First, Second; public Size1 Third; }
public struct Size128 { public Size64 First, Second; }
public struct Size129 { public Size64 First, Second; public Size1 Third; }
public struct Size130 { public Size65 First, Second; }
public struct Size131 { public Size65 First, Second; public Size1 Third; }
public struct Size132 { public Size66 First, Second; }
public struct Size133 { public Size66 First, Second; public Size1 Third; }
public struct Size134 { public Size67 First, Second; }
public struct Size135 { public Size67 First, Second; public Size1 Third; }
public struct Size136 { public Size68 First, Second; }
public struct Size137 { public Size68 First, Second; public Size1 Third; }
public struct Size138 { public Size69 First, Second; }
public struct Size139 { public Size69 First, Second; public Size1 Third; }
public struct Size140 { public Size70 First, Second; }
public struct Size141 { public Size70 First, Second; public Size1 Third; }
public struct Size142 { public Size71 First, Second; }
public struct Size143 { public Size71 First, Second; public Size1 Third; }
public struct Size144 { public Size72 First, Second; }
public struct Size145 { public Size72 First, Second; public Size1 Third; }
public struct Size146 { public Size73 First, Second; }
public struct Size147 { public Size73 First, Second; public Size1 Third; }
public struct Size148 { public Size74 First, Second; }
public struct Size149 { public Size74 First, Second; public Size1 Third; }
public struct Size150 { public Size75 First, Second; }
public struct Size151 { public Size75 First, Second; public Size1 Third; }
public struct Size152 { public Size76 First, Second; }
public struct Size153 { public Size76 First, Second; public Size1 Third; }
public struct Size154 { public Size77 First, Second; }
public struct Size155 { public Size77 First, Second; public Size1 Third; }
public struct Size156 { public Size78 First, Second; }
public struct Size157 { public Size78 First, Second; public Size1 Third; }
public struct Size158 { public Size79 First, Second; }
public struct Size159 { public Size79 First, Second; public Size1 Third; }
public struct Size160 { public Size80 First, Second; }
public struct Size161 { public Size80 First, Second; public Size1 Third; }
public struct Size162 { public Size81 First, Second; }
public struct Size163 { public Size81 First, Second; public Size1 Third; }
public struct Size164 { public Size82 First, Second; }
public struct Size165 { public Size82 First, Second; public Size1 Third; }
public struct Size166 { public Size83 First, Second; }
public struct Size167 { public Size83 First, Second; public Size1 Third; }
public struct Size168 { public Size84 First, Second; }
public struct Size169 { public Size84 First, Second; public Size1 Third; }
public struct Size170 { public Size85 First, Second; }
public struct Size171 { public Size85 First, Second; public Size1 Third; }
public struct Size172 { public Size86 First, Second; }
public struct Size173 { public Size86 First, Second; public Size1 Third; }
public struct Size174 { public Size87 First, Second; }
public struct Size175 { public Size87 First, Second; public Size1 Third; }
public struct Size176 { public Size88 First, Second; }
public struct Size177 { public Size88 First, Second; public Size1 Third; }
public struct Size178 { public Size89 First, Second; }
public struct Size179 { public Size89 First, Second; public Size1 Third; }
public struct Size180 { public Size90 First, Second; }
public struct Size181 { public Size90 First, Second; public Size1 Third; }
public struct Size182 { public Size91 First, Second; }
public struct Size183 { public Size91 First, Second; public Size1 Third; }
public struct Size184 { public Size92 First, Second; }
public struct Size185 { public Size92 First, Second; public Size1 Third; }
public struct Size186 { public Size93 First, Second; }
public struct Size187 { public Size93 First, Second; public Size1 Third; }
public struct Size188 { public Size94 First, Second; }
public struct Size189 { public Size94 First, Second; public Size1 Third; }
public struct Size190 { public Size95 First, Second; }
public struct Size191 { public Size95 First, Second; public Size1 Third; }
public struct Size192 { public Size96 First, Second; }
public struct Size193 { public Size96 First, Second; public Size1 Third; }
public struct Size194 { public Size97 First, Second; }
public struct Size195 { public Size97 First, Second; public Size1 Third; }
public struct Size196 { public Size98 First, Second; }
public struct Size197 { public Size98 First, Second; public Size1 Third; }
public struct Size198 { public Size99 First, Second; }
public struct Size199 { public Size99 First, Second; public Size1 Third; }
public struct Size200 { public Size100 First, Second; }
public struct Size201 { public Size100 First, Second; public Size1 Third; }
public struct Size202 { public Size101 First, Second; }
public struct Size203 { public Size101 First, Second; public Size1 Third; }
public struct Size204 { public Size102 First, Second; }
public struct Size205 { public Size102 First, Second; public Size1 Third; }
public struct Size206 { public Size103 First, Second; }
public struct Size207 { public Size103 First, Second; public Size1 Third; }
public struct Size208 { public Size104 First, Second; }
public struct Size209 { public Size104 First, Second; public Size1 Third; }
public struct Size210 { public Size105 First, Second; }
public struct Size211 { public Size105 First, Second; public Size1 Third; }
public struct Size212 { public Size106 First, Second; }
public struct Size213 { public Size106 First, Second; public Size1 Third; }
public struct Size214 { public Size107 First, Second; }
public struct Size215 { public Size107 First, Second; public Size1 Third; }
public struct Size216 { public Size108 First, Second; }
public struct Size217 { public Size108 First, Second; public Size1 Third; }
public struct Size218 { public Size109 First, Second; }
public struct Size219 { public Size109 First, Second; public Size1 Third; }
public struct Size220 { public Size110 First, Second; }
public struct Size221 { public Size110 First, Second; public Size1 Third; }
public struct Size222 { public Size111 First, Second; }
public struct Size223 { public Size111 First, Second; public Size1 Third; }
public struct Size224 { public Size112 First, Second; }
public struct Size225 { public Size112 First, Second; public Size1 Third; }
public struct Size226 { public Size113 First, Second; }
public struct Size227 { public Size113 First, Second; public Size1 Third; }
public struct Size228 { public Size114 First, Second; }
public struct Size229 { public Size114 First, Second; public Size1 Third; }
public struct Size230 { public Size115 First, Second; }
public struct Size231 { public Size115 First, Second; public Size1 Third; }
public struct Size232 { public Size116 First, Second; }
public struct Size233 { public Size116 First, Second; public Size1 Third; }
public struct Size234 { public Size117 First, Second; }
public struct Size235 { public Size117 First, Second; public Size1 Third; }
public struct Size236 { public Size118 First, Second; }
public struct Size237 { public Size118 First, Second; public Size1 Third; }
public struct Size238 { public Size119 First, Second; }
public struct Size239 { public Size119 First, Second; public Size1 Third; }
public struct Size240 { public Size120 First, Second; }
public struct Size241 { public Size120 First, Second; public Size1 Third; }
public struct Size242 { public Size121 First, Second; }
public struct Size243 { public Size121 First, Second; public Size1 Third; }
public struct Size244 { public Size122 First, Second; }
public struct Size245 { public Size122 First, Second; public Size1 Third; }
public struct Size246 { public Size123 First, Second; }
public struct Size247 { public Size123 First, Second; public Size1 Third; }
public struct Size248 { public Size124 First, Second; }
public struct Size249 { public Size124 First, Second; public Size1 Third; }
public struct Size250 { public Size125 First, Second; }
public struct Size251 { public Size125 First, Second; public Size1 Third; }
public struct Size252 { public Size126 First, Second; }
public struct Size253 { public Size126 First, Second; public Size1 Third; }
public struct Size254 { public Size127 First, Second; }
public struct Size255 { public Size127 First, Second; public Size1 Third; }
public struct Size256 { public Size128 First, Second; }
