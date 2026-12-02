using StarLevelSystem.modules;
using StarLevelSystem.modules.Exclusion;
using System;
using System.Collections.Generic;
using System.Linq;

namespace StarLevelSystem.common
{
    internal static partial class TerminalManager
    {
        private static void RegisterMetaCommands()
        {
            _ = new SLSCommand("sls-help",
                "Format: [optional: area] Lists the StarLevelSystem console commands, optionally just one area. eg: sls-help loc",
                Help, CommandArea.Meta, HelpOptions);

            _ = new SLSCommand("sls-api",
                "Format: [optional: near] Shows the API version, what other mods registered, and with near, which parts of nearby creatures other mods keep. eg: sls-api near",
                ApiStatus, CommandArea.Meta, input => input.Length <= 2 ? new List<string>() { "near" } : new List<string>());
        }

        private const float ApiNearRange = 20f;

        private static void ApiStatus(SLSCommandArgs args)
        {
            args.Output.Info($"Star Level System API version {APIReciever.ApiVersion}.");
            args.Output.Detail("  Guarantees: " + string.Join(", ", APIReciever.AllCapabilities.Select(cap => $"{cap.Key} {cap.Value}")));
            args.Output.Detail("  Creature exclusions from: " + Listed(CreatureExclusion.Sources));
            args.Output.Detail("  Area protections from: " + Listed(WorldProtection.AreaSources));
            args.Output.Detail("  Object protections from: " + Listed(WorldProtection.ObjectSources));

            if (string.Equals(args.Args.GetString(0, null), "near", StringComparison.OrdinalIgnoreCase) == false) { return; }
            if (args.HasCenter == false)
            {
                args.Output.Error("near needs a player position.");
                return;
            }
            int shown = 0;
            foreach (Character chara in SLSExtensions.GetCharactersInRange(args.Center, ApiNearRange))
            {
                if (chara.IsPlayer()) { continue; }
                Excluded excluded = CreatureExclusion.Get(chara);
                if (excluded == Excluded.None) { continue; }
                args.Output.Detail($"  {chara.name} ({chara.GetZDOID()}): {excluded}");
                shown++;
            }
            args.Output.Info(shown == 0 ? $"No creature within {ApiNearRange}m is left to another mod." : $"{shown} creatures within {ApiNearRange}m are left to other mods.");
        }

        private static string Listed(IEnumerable<string> sources)
        {
            string listed = string.Join(", ", sources);
            return listed.Length == 0 ? "none" : listed;
        }

        private static List<string> HelpOptions(string[] input)
        {
            if (input.Length > 2) { return new List<string>(); }
            return Enum.GetNames(typeof(CommandArea)).Where(name => name != CommandArea.Meta.ToString()).ToList();
        }

        private static void Help(SLSCommandArgs args)
        {
            CommandArea? only = null;
            string filter = args.Args.GetString(0, null);
            if (filter != null)
            {
                if (Enum.TryParse(filter, true, out CommandArea parsed)) { only = parsed; }
                else
                {
                    args.Output.Warning($"Unknown area '{filter}'. Areas: {string.Join(", ", HelpOptions(new string[] { "sls-help", "" }))}");
                    return;
                }
            }

            // Help is for the person typing it; echoing the whole listing into the BepInEx log is noise.
            args.Output.Info("StarLevelSystem commands:", log: false);

            foreach (IGrouping<CommandArea, SLSCommand> group in Registry.Values
                .Where(command => command.HideFromHelp == false)
                .Where(command => only == null || command.Area == only.Value)
                .GroupBy(command => command.Area)
                .OrderBy(group => group.Key.ToString()))
            {
                args.Output.Info($"  [{group.Key}]", log: false);
                foreach (SLSCommand command in group.OrderBy(command => command.Command))
                {
                    args.Output.Detail($"    {command.Command}{Tags(command)} - {command.Description}", log: false);
                    string aliases = AliasesOf(command);
                    if (aliases.Length > 0)
                    {
                        args.Output.Detail($"      also accepts: {aliases}", log: false);
                    }
                }
            }
        }

        private static string Tags(SLSCommand command)
        {
            List<string> tags = new List<string>();
            if (command.IsCheat) { tags.Add("cheat"); }
            if (command.RequiresAdmin) { tags.Add("admin"); }
            if (command.ServerAuthoritative) { tags.Add("server"); }
            return tags.Count == 0 ? string.Empty : $" ({string.Join(", ", tags)})";
        }

        // The old, pre-rename names are registered as hidden aliases so existing docs and macros keep
        // working; surface them here so the rename is discoverable rather than silent.
        private static string AliasesOf(SLSCommand command)
        {
            return string.Join(", ", Registry.Values
                .Where(other => other.HideFromHelp && other.Canonical == command.Command)
                .Select(other => other.Command)
                .OrderBy(name => name));
        }
    }
}
