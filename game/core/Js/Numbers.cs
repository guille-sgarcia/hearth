using System.Globalization;

namespace Hearth.Core.Js;

/// <summary>Numbers in a sentence or a key: the same in every language the machine may speak.</summary>
public static class Numbers
{
    public static string Written(this double number, string format = "0") => number.ToString(format, CultureInfo.InvariantCulture);
}
