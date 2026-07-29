using System.Reflection;
using HarmonyLib;
using OuterWildsTelemetry.Trackers;

namespace OuterWildsTelemetry.Patches;

[HarmonyPatch]
internal static class ShipLogRevealPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(ShipLogManager), "RevealFact");

    private static void Postfix(string id, bool __result)
    {
        if (__result)
            OuterWildsTelemetryMod.TryPublishExternal(
                "SHIP_LOG_FACT_REVEALED",
                ("factId", id));
    }
}

[HarmonyPatch]
internal static class SignalIdentifiedPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(AudioSignal), "IdentifySignal");

    private static void Postfix(AudioSignal __instance)
    {
        OuterWildsTelemetryMod.TryPublishExternal(
            "SIGNAL_IDENTIFIED",
            ("signal", __instance == null
                ? null
                : AudioSignal.SignalNameToString(__instance.GetName())));
    }
}

[HarmonyPatch]
internal static class ProbePhotoPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(ProbeLauncher), "TakeSnapshotWithCamera");

    private static void Postfix() =>
        OuterWildsTelemetryMod.TryPublishExternal("PROBE_PHOTO_TAKEN");
}

[HarmonyPatch]
internal static class TranslatorTextPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(NomaiTranslatorProp), "DisplayTextNode");

    private static void Postfix(NomaiTranslatorProp __instance)
    {
        var text = __instance == null
            ? null
            : AccessTools.Field(typeof(NomaiTranslatorProp), "_translatedText")
                ?.GetValue(__instance) as string;
        if (!string.IsNullOrWhiteSpace(text))
            OuterWildsTelemetryMod.TryPublishExternal(
                "NOMAI_TEXT_REVEALED",
                ("object", ReadableNames.ObjectName(__instance.gameObject)),
                ("text", text.Length > 500 ? text.Substring(0, 500) : text));
    }
}

[HarmonyPatch]
internal static class ItemInsertedPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(OWItemSocket), "PlaceIntoSocket");

    private static void Postfix(OWItem item, bool __result)
    {
        if (__result)
            OuterWildsTelemetryMod.TryPublishExternal(
                "ITEM_INSERTED",
                ("item", ItemName(item)));
    }

    private static string ItemName(OWItem item) =>
        item == null
            ? null
            : SafeDisplayName(item) ?? ReadableNames.ObjectName(item.gameObject);

    private static string SafeDisplayName(OWItem item)
    {
        try
        {
            return item.GetDisplayName();
        }
        catch
        {
            return null;
        }
    }
}

[HarmonyPatch]
internal static class ItemRemovedPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(typeof(OWItemSocket), "RemoveFromSocket");

    private static void Postfix(OWItem __result)
    {
        if (__result != null)
            OuterWildsTelemetryMod.TryPublishExternal(
                "ITEM_REMOVED",
                ("item", ReadableNames.ObjectName(__result.gameObject)));
    }
}
