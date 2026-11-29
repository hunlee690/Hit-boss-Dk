using System;
using System.Collections.Generic;

namespace HitBoss.Purchases
{
    public static class GemProducts
    {
        public const string Small = "gems_200", Medium = "gems_450", Large = "gems_1000";
        public static IReadOnlyList<string> Ids { get; } = Array.AsReadOnly(new[] { Small, Medium, Large });
        public static bool Contains(string id) => id == Small || id == Medium || id == Large;
        public static int Amount(string id) => id == Small ? 200 : id == Medium ? 450 : id == Large ? 1000 : 0;
    }
}
