// SPDX-License-Identifier: GPL-3.0-only

using KM.Core.Diagnostics;
using KM.SwSh.Restoration;

namespace KM.SwSh.MoveRestoration;

/// <summary>Keep the innermost failing step. Shared resources have no individual move ID.</summary>
public static class SwShMoveRestorationFailure
{
    private const string Prefix = "moveRestoration:";
    private const string Code = "KM-SWSH-MOVE-RESTORATION-";

    internal static InvalidDataException Invalid(string step, string reason, int id, string message) =>
        DiagnosticFailure.Invalid(FailureCode(step), message, Field(step, reason, id));

    private static string FailureCode(string step) =>
        Code + (step is "overlay" or "mergeText" ? "SOURCE-INVALID" : "DONOR");

    internal static string Field(string step, string reason, int id = 0, SwShRestorationDonor? donor = null)
    {
        var source = (id == 0 ? donor : SwShMoveRestoration.SourceFor(id)) switch
        {
            SwShRestorationDonor.LegendsArceus => "legendsArceus",
            SwShRestorationDonor.ScarletViolet => "scarletViolet",
            SwShRestorationDonor.LegendsZA => "legendsZA",
            _ => id == 0 ? "shared" : "base"
        };
        return FormattableString.Invariant($"{Prefix}{step}:{reason}:{source}:{id}");
    }

    public static void During(string step, int id, Action operation, SwShRestorationDonor? donor = null) =>
        During(step, id, () => { operation(); return true; }, donor);

    public static T During<T>(string step, int id, Func<T> operation, SwShRestorationDonor? donor = null)
    {
        try { return operation(); }
        catch (Exception ex) when (DiagnosticFailure.From(ex) is null && ex is
            InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or OverflowException
            or InvalidOperationException or FormatException or NotSupportedException or DllNotFoundException
            or EntryPointNotFoundException or BadImageFormatException or System.Text.Json.JsonException)
        {
            throw DiagnosticFailure.Invalid(FailureCode(step), ex.Message, Describe(ex, step, id, donor), ex);
        }
    }

    internal static string Describe(Exception ex, string step, int id = 0, SwShRestorationDonor? donor = null)
    {
        if (DiagnosticFailure.From(ex)?.Field is { } field && field.StartsWith(Prefix, StringComparison.Ordinal))
            return field;
        var reason = ex is InvalidDataException ? ex.Message switch
        {
            _ when step == "installedAnimation" => "invalidAnimation",
            _ when ex.Message.StartsWith("Select the ", StringComparison.Ordinal) => "sourceNotSelected",
            _ when ex.Message.StartsWith("The staged assets for move ", StringComparison.Ordinal) => "artifactChanged",
            _ when ex.Message.StartsWith("Move restoration would replace ", StringComparison.Ordinal) => "occupiedDestination",
            _ when ex.Message.StartsWith("Nightmare's original effect ", StringComparison.Ordinal) => "effectChanged",
            _ when ex.Message.StartsWith("Missing donor move sound ", StringComparison.Ordinal) => "missingSound",
            _ when ex.Message.StartsWith("Unrecognized ", StringComparison.Ordinal) && step == "mechanics" => "unsupportedEffect",
            _ when ex.Message.EndsWith(" is missing or disabled.", StringComparison.Ordinal) => "missingOrDisabled",
            "Unexpected move table expansion." => "expansionMismatch",
            "Move restoration output did not round trip." => "outputMismatch",
            "The move sound package changed during preparation." => "sourceChanged",
            _ => SwShRestorationFailure.Reason(ex)
        } : SwShRestorationFailure.Reason(ex);
        return Field(step, reason, id, donor);
    }
}
