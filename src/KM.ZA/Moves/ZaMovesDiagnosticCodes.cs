// SPDX-License-Identifier: GPL-3.0-only

namespace KM.ZA.Moves;

internal static class ZaMovesDiagnosticCodes
{
    public const string HitboxUnavailable = "KM-ZA-MOVES-HITBOX-UNAVAILABLE";
    public const string HitboxSourceStale = "KM-ZA-MOVES-HITBOX-SOURCE-STALE";
    public const string HitboxConflict = "KM-ZA-MOVES-HITBOX-CONFLICT";
    public const string HitboxVerification = "KM-ZA-MOVES-HITBOX-VERIFICATION-FAILED";
    public const string HitboxPack = "KM-ZA-MOVES-HITBOX-PACK-INVALID";
    public const string HitboxMode = "KM-ZA-MOVES-HITBOX-OUTPUT-UNSUPPORTED";
    public const string WazaVerificationFailed = "KM-ZA-MOVES-WAZA-VERIFICATION-FAILED";
    public const string WazaPreservationFailed = "KM-ZA-MOVES-WAZA-PRESERVATION-FAILED";
    public const string RuntimeVariantAmbiguous = "KM-ZA-MOVES-RUNTIME-VARIANT-AMBIGUOUS";
    public const string RuntimeRestoreVerificationFailed = "KM-ZA-MOVES-RUNTIME-RESTORE-VERIFICATION-FAILED";
    public const string RuntimeVariantVerificationFailed = "KM-ZA-MOVES-RUNTIME-VARIANT-VERIFICATION-FAILED";
    public const string RuntimeFieldMissing = "KM-ZA-MOVES-RUNTIME-FIELD-MISSING";
    public const string TimingProfileApplyFailed = "KM-ZA-MOVES-TIMING-PROFILE-APPLY-FAILED";
    public const string TimingProfileMissing = "KM-ZA-MOVES-TIMING-PROFILE-MISSING";
    public const string TimingProfileVerificationFailed = "KM-ZA-MOVES-TIMING-PROFILE-VERIFICATION-FAILED";
}
