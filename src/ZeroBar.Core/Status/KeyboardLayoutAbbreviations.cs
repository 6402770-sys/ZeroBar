namespace ZeroBar.Core.Status;

/// <summary>
/// La etiqueta corta de cada distribución de teclado que el indicador de entrada de Windows pone debajo del idioma (la segunda línea:
/// "LAA" en "ESP / LAA"), por KLID (el nombre de la clave de <c>Keyboard Layouts</c>). Windows no la expone por ninguna API: es una tabla
/// fija de <c>windowsudk.shellcommon.dll</c> (pares KLID → texto; los mismos textos son las cadenas 5001–5224 de <c>InputSwitch.dll</c>).
/// Copiada tal cual de la de Windows 26300 (verificado el 2026-12-11: 0000080A → LAA, 00000409 → US); una distribución que no está
/// (propia, de MSKLC, un IME) no tiene etiqueta de Windows y el que llama decide qué mostrar.
/// </summary>
public static class KeyboardLayoutAbbreviations
{
    /// <summary>La etiqueta de Windows de la distribución <paramref name="klid"/>, o null si Windows no tiene una.</summary>
    public static string? For(uint klid) => s_table.GetValueOrDefault(klid);

    private static readonly Dictionary<uint, string> s_table = new()
    {
        [0x00000401] = "101", [0x00010401] = "102", [0x00020401] = "102A", [0x00030401] = "101A", [0x00000402] = "BGT", [0x00010402] = "BGL",
        [0x00020402] = "BGP", [0x00030402] = "BG", [0x00040402] = "BGPT", [0x00000404] = "ZHT", [0x00000405] = "CS", [0x00010405] = "CSQ",
        [0x00020405] = "CSP", [0x00000406] = "DA", [0x00000407] = "DE", [0x00010407] = "DEI", [0x00020407] = "DE1", [0x00030407] = "DE2",
        [0x00000408] = "EL", [0x00010408] = "220", [0x00020408] = "319", [0x00030408] = "220L", [0x00040408] = "319L", [0x00050408] = "ELL",
        [0x00060408] = "ELP", [0x00000409] = "US", [0x00010409] = "DV", [0x00020409] = "INTL", [0x00030409] = "DVL", [0x00040409] = "DVR",
        [0x00050409] = "USIA", [0x00060409] = "CMK", [0x0000040A] = "ES", [0x0001040A] = "ESV", [0x0000040B] = "FI", [0x0000040C] = "FR",
        [0x0001040C] = "FRA", [0x0002040C] = "FRB", [0x0000040D] = "HE", [0x0002040D] = "HE3", [0x0003040D] = "HS2", [0x0000040E] = "HU",
        [0x0001040E] = "H101", [0x0000040F] = "IS", [0x00000410] = "IT", [0x00010410] = "142", [0x00000411] = "JA", [0x00000412] = "KO",
        [0x00000413] = "NL", [0x00000414] = "NO", [0x00000415] = "PLP", [0x00010415] = "214", [0x00000416] = "PTB", [0x00010416] = "PTB2",
        [0x00000418] = "RO", [0x00010418] = "ROS", [0x00020418] = "ROP", [0x00000419] = "RU", [0x00010419] = "RUT", [0x00020419] = "RUM",
        [0x0000041A] = "ST", [0x0000041B] = "SK", [0x0001041B] = "SKQ", [0x0000041C] = "SQ", [0x0000041D] = "SV", [0x0000041E] = "TH",
        [0x0001041E] = "TH1", [0x0002041E] = "TH2", [0x0003041E] = "TH3", [0x0000041F] = "TRQ", [0x0001041F] = "TRF", [0x00000420] = "UR",
        [0x00000422] = "UKR", [0x00020422] = "UKRE", [0x00000423] = "BE", [0x00000424] = "SL", [0x00000425] = "ET", [0x00000426] = "LV",
        [0x00010426] = "LVQ", [0x00020426] = "LVS", [0x00000427] = "LTI", [0x00010427] = "LT", [0x00020427] = "LTS", [0x00000428] = "TG",
        [0x00000429] = "FA", [0x00050429] = "FAS", [0x0000042A] = "VI", [0x0000042B] = "HYE", [0x0001042B] = "HYW", [0x0002042B] = "HYP",
        [0x0003042B] = "HYT", [0x0000042C] = "AZL", [0x0001042C] = "AZS", [0x0000042E] = "SBL", [0x0001042E] = "SBX", [0x0002042E] = "SBS",
        [0x0000042F] = "MF", [0x0001042F] = "MFS", [0x00000432] = "TN", [0x00000437] = "KA", [0x00010437] = "KA3", [0x00020437] = "KA1",
        [0x00030437] = "KA4", [0x00040437] = "KA2", [0x00000438] = "FO", [0x00000439] = "DEV", [0x00010439] = "HI", [0x0000043A] = "MT47",
        [0x0001043A] = "MT48", [0x0000043B] = "NBS", [0x0001043B] = "SEN", [0x0000043F] = "KK", [0x00000440] = "KYC", [0x00000442] = "TK",
        [0x00000444] = "TTL", [0x00010444] = "TT", [0x00000445] = "BN", [0x00010445] = "BN1", [0x00020445] = "BN2", [0x00000446] = "PA",
        [0x00000447] = "GU", [0x00000448] = "OR", [0x00000449] = "TA", [0x00020449] = "99", [0x0000044A] = "TE", [0x0000044B] = "KN",
        [0x0000044C] = "ML", [0x0000044D] = "AS", [0x0000044E] = "MR", [0x00000450] = "MNC", [0x00000451] = "BO", [0x00010451] = "BOD",
        [0x00000452] = "UKX", [0x00000453] = "KM", [0x00010453] = "KM1", [0x00000454] = "LO", [0x0000045A] = "SY", [0x0001045A] = "SY2",
        [0x0000045B] = "SI", [0x0001045B] = "SI9", [0x0000045C] = "CHR", [0x0001045C] = "CHRP", [0x0001045D] = "IUN", [0x0002045D] = "INAT",
        [0x00000461] = "NE", [0x00000463] = "PS", [0x00000465] = "DV1", [0x00010465] = "DV2", [0x00000468] = "HA", [0x0000046A] = "YO",
        [0x0000046C] = "NSO", [0x0000046D] = "BA", [0x0000046E] = "LB", [0x0000046F] = "KL", [0x00000470] = "IG", [0x00000474] = "GN",
        [0x00000475] = "HWN", [0x00000480] = "UG1", [0x00010480] = "UG", [0x00000481] = "MI", [0x00000485] = "SAK", [0x00000488] = "WO",
        [0x00000492] = "CKB", [0x00000804] = "ZHS", [0x00000807] = "SG", [0x00000809] = "UK", [0x0000080A] = "LAA", [0x0000080C] = "BEFR",
        [0x0001080C] = "BEC", [0x00000813] = "BEP", [0x00000816] = "PT", [0x0000081A] = "SRL", [0x0000082C] = "AZC", [0x0000083B] = "SVS",
        [0x0001083B] = "FIS", [0x0002083B] = "SEF", [0x00000843] = "UZC", [0x00000850] = "MN", [0x00010850] = "TMS", [0x00020850] = "TMM",
        [0x0000085D] = "IUL", [0x0000085F] = "CAT", [0x00010C00] = "MY", [0x00020C00] = "XDAI", [0x00030C00] = "DAI", [0x00040C00] = "SGA",
        [0x00070C00] = "LISB", [0x00080C00] = "LISS", [0x00090C00] = "NKO", [0x000A0C00] = "BSB", [0x000B0C00] = "BG", [0x000C0C00] = "GT",
        [0x000D0C00] = "OCH", [0x000E0C00] = "OS", [0x000F0C00] = "OIT", [0x00100C00] = "SOR", [0x00110C00] = "JV", [0x00120C00] = "FT",
        [0x00000C04] = "ZHHK", [0x00000C0C] = "FRCA", [0x00000C1A] = "SRC", [0x00001004] = "ZHSG", [0x00001009] = "CAFR", [0x00011009] = "CMS",
        [0x0000100C] = "SF", [0x0000105F] = "TF", [0x0001105F] = "TF2", [0x00001404] = "ZHMO", [0x00001809] = "GA", [0x00011809] = "GD",
        [0x0000201A] = "BSC", [0x00004009] = "IN",
    };
}
