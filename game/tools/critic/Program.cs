using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var rest = args.Skip(1).ToArray();
switch (args[0])
{
    case "lives": Critic.Lives.Run(rest); break;
    case "cabs": Critic.Cabs.Run(rest); break;
    case "homes": Critic.Homes.Run(rest); break;
    case "cases": Critic.Cases.Run(rest); break;
}
