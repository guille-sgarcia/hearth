using System;
using System.Collections.Generic;
using System.Globalization;
using Hearth.Core.Sim.Look;
using Hearth.People;
using Hearth.People.LookData;

namespace Hearth.MotionTool;

/// <summary>The people the meter looks at: every top and bottom, slim and heavy, short and tall.</summary>
public static class Wardrobes
{
    public static List<(string Name, Appearance Look)> All()
    {
        var a = Studio.Row();
        (string, Appearance) Of(string name, int who, string set)
        {
            var l = a[who].Clone();
            foreach (var kv in set.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = kv.Split(':');
                var prop = typeof(Appearance).GetProperty(char.ToUpperInvariant(p[0][0]) + p[0][1..]);
                if (prop is null) l.SetExtra(p[0], p[1]);
                else prop.SetValue(l, prop.PropertyType == typeof(double) ? double.Parse(p[1], CultureInfo.InvariantCulture) : p[1]);
            }
            return (name, l);
        }
        (string, Appearance) Young(string name, int who, string set, double years)
        {
            var l = Of(name, who, set).Item2; l.SetExtra("years", years);
            return (name, Growth.AsYoung(l));
        }
        return
        [
            Of("skirt", 0, "bottomStyle:skirt bottom:#8a3a4a"),
            Of("mini", 2, "bottomStyle:mini topStyle:tank hair:pony"),
            Of("dress", 0, "topStyle:dress top:#2f6f8f hair:waves"),
            Of("dress-heavy", 2, "topStyle:dress top:#2f6f8f weight:0.95 hair:bob"),
            Of("dress-slim", 0, "topStyle:dress top:#2f6f8f weight:0.08 height:0.9 hair:tie"),
            Of("skirt-heavy", 0, "topStyle:sweater bottomStyle:skirt bottom:#8a3a4a weight:0.95 height:0.15 hair:curls"),
            Of("jeans", 0, "topStyle:tee bottomStyle:jeans hair:bob"),
            Of("cardigan", 2, "topStyle:cardigan top:#e8d9b0 topAccent:#5a7a9a bottomStyle:leggings hair:long"),
            Of("croptop", 0, "topStyle:croptop top:#c8202c bottomStyle:jeans hair:pony"),
            Of("shorts", 0, "topStyle:tank bottomStyle:shorts bottom:#8a7a66 hair:tie"),
            Of("hoodie", 1, "topStyle:hoodie top:#5a6a7a bottomStyle:jeans bottom:#3a4a6a"),
            Of("shirt", 1, "topStyle:collar top:#dfe8f2 bottomStyle:trousers hair:sidepart"),
            Of("sweater-heavy", 1, "topStyle:sweater top:#8a5a3c bottomStyle:trousers weight:0.95 height:0.9"),
            Of("tee-slim", 1, "topStyle:tee bottomStyle:shorts weight:0.08 height:0.1 hair:buzz"),
            Of("towel", 0, "topStyle:towel top:#e9d3c2 topAccent:#c98d78 shoeStyle:barefoot hair:waves"),
            Of("towel-heavy", 2, "topStyle:towel top:#bcd3dd topAccent:#5e8ea3 shoeStyle:barefoot weight:0.95 hair:bob"),
            Of("towel-man", 1, "topStyle:towel top:#bcd3dd topAccent:#5e8ea3 shoeStyle:barefoot hair:sidepart"),
            Young("towel-child", 1, "topStyle:towel top:#e8cf8b topAccent:#c08a3a shoeStyle:barefoot hair:sidepart", 8),
            Of("sport", 0, "topStyle:tee top:#e4572e topAccent:#26323d bottomStyle:leggings bottom:#26323d shoeStyle:sneakers hair:tie"),
            Of("sport-heavy", 0, "topStyle:tank top:#e4572e topAccent:#26323d bottomStyle:leggings bottom:#26323d shoeStyle:sneakers weight:0.7 hair:tie"),
            Of("swim", 0, "topStyle:tank top:#1f6d78 bottomStyle:shorts bottom:#1a4a58 shoeStyle:barefoot hair:tie"),
        ];
    }
}
