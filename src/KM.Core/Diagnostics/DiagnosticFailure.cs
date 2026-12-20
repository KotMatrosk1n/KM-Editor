// SPDX-License-Identifier: GPL-3.0-only

namespace KM.Core.Diagnostics;

/// <summary>Preserve a specific reason through existing InvalidDataException handlers.</summary>
public sealed record DiagnosticFailure(string Code, string? Field = null)
{
    private static readonly object Key = new();

    public static InvalidDataException Invalid(string code, string message, string? field = null, Exception? cause = null)
    {
        var exception = new InvalidDataException(message, cause);
        exception.Data[Key] = new DiagnosticFailure(code, field);
        return exception;
    }

    public static DiagnosticFailure? From(Exception exception) => exception.Data[Key] as DiagnosticFailure;
}
