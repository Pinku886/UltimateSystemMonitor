using System.Collections.Generic;

namespace UltimateSystemMonitor.Helpers
{
    public static class IconService
    {
        public static string GetIcon(string feature, string style)
        {
            if (string.IsNullOrEmpty(style)) style = "Standard";

            var set = GetSet(style);
            if (set.TryGetValue(feature, out var glyph))
            {
                return glyph;
            }

            // Fallback to Standard
            return GetSet("Standard").GetValueOrDefault(feature, "\uE9D8");
        }

        public static List<string> GetGenericIconsForFeature(string feature)
        {
            switch (feature)
            {
                case "CPU": 
                    return new List<string> { 
                        "\uE9D8", "\uEBD2", "\uEE95", "\uE950", "\uE770", "\uE995", "\uEA3A", "\uEBD3",
                        "\uEB41", "\uE9F3", "\uE719", "\uE8D2", "\uE921", "\uEA37", "\uEB43", "\uE73F",
                        "\uEC14", "\uEC43", "\uEF2E"
                    };
                case "RAM":
                    return new List<string> { 
                        "\uE822", "\uE9D9", "\uE8C7", "\uE93B", "\uEA3B", "\uE996", "\uE7F1", "\uEA12",
                        "\uE8A1", "\uEC05", "\uEBCE", "\uE9D0", "\uE9F2", "\uE81F", "\uE753", "\uEBC5",
                        "\uE964", "\uEC11", "\uEC12", "\uEC13", "\uECC6", "\uEF31"
                    };
                case "GPU":
                    return new List<string> { 
                        "\uE9F1", "\uE8B0", "\uE722", "\uEADF", "\uEA3C", "\uE997", "\uE93E", "\uE7F8",
                        "\uE7B5", "\uE8AA", "\uE8B4", "\uE8D0", "\uEE71", "\uE7AD", "\uE922", "\uE754"
                    };
                case "NetUp":
                    return new List<string> { 
                        "\uE898", "\uE83D", "\uE74C", "\uE11C", "\uE72E", "\uEA6A", "\uE839", "\uEB01",
                        "\uE117", "\uE9D6", "\uE8C0", "\uE945", "\uE774", "\uE703", "\uEA24", "\uEBE7",
                        "\uE70E", "\uE752", "\uE74A", "\uE78B", "\uE803", "\uE812", "\uE879", "\uE87F",
                        "\uE935", "\uE96D", "\uEB0F", "\uEBE6", "\uEDD7", "\uEDDB", "\uF0AD"
                    };
                case "NetDown":
                    return new List<string> { 
                        "\uE896", "\uE845", "\uE74B", "\uE118", "\uE72D", "\uEA69", "\uE839", "\uEB02",
                        "\uE110", "\uE9D5", "\uE8BF", "\uE940", "\uE774", "\uE703", "\uEA25", "\uEBE6",
                        "\uE70D", "\uE802", "\uE80C", "\uE813", "\uE936", "\uE96E", "\uEB11", "\uEBD3",
                        "\uEDD8", "\uEDDC", "\uF0AE"
                    };
                case "Disk":
                case "DiskIO":
                    return new List<string> { 
                        "\uEBC3", "\uE1A5", "\uE9B9", "\uEA0B", "\uE770", "\uE8D1", "\uE7FC", "\uE8F1",
                        "\uE8B9", "\uEBC2", "\uE968", "\uEF3B", "\uED25", "\uE9D4", "\uEBC8", "\uE9A1"
                    };
                case "Temp":
                    return new List<string> { 
                        "\uE9CA", "\uEA08", "\uEC4A", "\uECC5", "\uE930", "\uE947", "\uE110", "\uE934",
                        "\uE706", "\uE7E3", "\uEA2D", "\uED39", "\uE94D", "\uEE3F", "\uEB43", "\uE77B"
                    };
                case "Daily":
                    return new List<string> { 
                        "\uECAD", "\uE771", "\uE81C", "\uE787", "\uE121", "\uEA1D", "\uE916", "\uE129",
                        "\uE91D", "\uE823", "\uEBCB", "\uEFB5", "\uE7E6", "\uE931", "\uEBD6", "\uE9A6",
                        "\uE753", "\uE700", "\uE71D", "\uE731", "\uE770", "\uE774", "\uE80A", "\uE954",
                        "\uEBC9", "\uEBD2", "\uEC1B", "\uED28", "\uEDAD", "\uF0E9", "\uEDE3", "\uEE92",
                        "\uF178", "\uF22C", "\uF272", "\uF26B", "\uF259"
                    };
                default:
                    return new List<string> { "\uE700" };
            }
        }

        private static Dictionary<string, string> GetSet(string style)
        {
            switch (style)
            {
                case "Professional":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE9D8" }, { "RAM", "\uE93B" }, { "GPU", "\uE9F1" },
                        { "NetUp", "\uE83D" }, { "NetDown", "\uE845" }, { "Disk", "\uEBC3" },
                        { "DiskIO", "\uE9B9" }, { "Temp", "\uE9CA" }, { "Daily", "\uE701" }
                    };
                case "Modern Dashboard":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE950" }, { "RAM", "\uE7F1" }, { "GPU", "\uE8B0" },
                        { "NetUp", "\uE74A" }, { "NetDown", "\uE74B" }, { "Disk", "\uEBC3" },
                        { "DiskIO", "\uE7C3" }, { "Temp", "\uE930" }, { "Daily", "\uECAD" }
                    };
                case "Technical":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uEBD2" }, { "RAM", "\uE9D9" }, { "GPU", "\uE93E" },
                        { "NetUp", "\uE11C" }, { "NetDown", "\uE118" }, { "Disk", "\uE1A5" },
                        { "DiskIO", "\uE81F" }, { "Temp", "\uE7AD" }, { "Daily", "\uE121" }
                    };
                case "Minimalist":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE720" }, { "RAM", "\uE93B" }, { "GPU", "\uE722" },
                        { "NetUp", "\uE839" }, { "NetDown", "\uE839" }, { "Disk", "\uE1A5" },
                        { "DiskIO", "\uE9D9" }, { "Temp", "\uE7AD" }, { "Daily", "\uEA1D" }
                    };
                case "Solid Bold":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE995" }, { "RAM", "\uE996" }, { "GPU", "\uE997" },
                        { "NetUp", "\uEB01" }, { "NetDown", "\uEB02" }, { "Disk", "\uE7C3" },
                        { "DiskIO", "\uE8F1" }, { "Temp", "\uE947" }, { "Daily", "\uE129" }
                    };
                case "Geometric":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uEA3A" }, { "RAM", "\uEA3B" }, { "GPU", "\uEA3C" },
                        { "NetUp", "\uEA6A" }, { "NetDown", "\uEA69" }, { "Disk", "\uEA0B" },
                        { "DiskIO", "\uEA12" }, { "Temp", "\uEA08" }, { "Daily", "\uEA1D" }
                    };
                case "Legacy":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE770" }, { "RAM", "\uE823" }, { "GPU", "\uE7F8" },
                        { "NetUp", "\uE117" }, { "NetDown", "\uE117" }, { "Disk", "\uEBC3" },
                        { "DiskIO", "\uEBC2" }, { "Temp", "\uE7AD" }, { "Daily", "\uE707" }
                    };
                case "Compact Text":
                    return new Dictionary<string, string>
                    {
                        { "CPU", "C" }, { "RAM", "R" }, { "GPU", "G" },
                        { "NetUp", "U" }, { "NetDown", "D" }, { "Disk", "S" },
                        { "DiskIO", "I" }, { "Temp", "T" }, { "Daily", "A" }
                    };
                case "Standard":
                default:
                    return new Dictionary<string, string>
                    {
                        { "CPU", "\uE9D8" }, { "RAM", "\uE822" }, { "GPU", "\uE9F1" },
                        { "NetUp", "\uE898" }, { "NetDown", "\uE896" }, { "Disk", "\uEBC3" },
                        { "DiskIO", "\uE9D9" }, { "Temp", "\uE9CA" }, { "Daily", "\uECAD" }
                    };
            }
        }
    }
}
