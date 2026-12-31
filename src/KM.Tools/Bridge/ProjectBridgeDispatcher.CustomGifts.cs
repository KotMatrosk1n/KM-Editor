// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using KM.Core.Projects;
using KM.Api.CustomGifts;
using KM.Api.Gifts;
using KM.Api.Editing;
using KM.SwSh.CustomGifts;

namespace KM.Tools.Bridge;

public sealed partial class ProjectBridgeDispatcher
{
    private string DispatchLoadCustomGifts(string requestJson)
    {
        var request = DeserializeRequest<LoadCustomGiftsRequest>(requestJson);
        var paths = ProjectBridgeMapper.ToCore(request.Payload.Paths);
        if (paths.SelectedGame == ProjectGame.ZA)
            return SerializeSuccess(new LoadCustomGiftsResponse(LoadZaGifts(paths)), request.RequestId);
        return SerializeSuccess(new LoadCustomGiftsResponse(ToDto(customGiftService.Load(
            ProjectBridgeMapper.ToCore(request.Payload.Paths)))), request.RequestId);
    }

    private CustomGiftWorkflowDto LoadZaGifts(ProjectPaths paths)
    {
        var workflow = zaWorkflowService.LoadMysteryGifts(paths);
        return new(workflow.CanEdit, "za", false, null, [],
            workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray(),
            JsonSerializer.SerializeToElement(new { workflow.Revision, workflow.Library, workflow.Choices, workflow.ReceiverIssue, workflow.ReceiverUpdateAvailable, workflow.EventIssues },
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    private string DispatchStageCustomGifts(string requestJson)
    {
        var request = DeserializeRequest<StageCustomGiftsRequest>(requestJson);
        var payload = request.Payload;
        var paths = ProjectBridgeMapper.ToCore(payload.Paths);
        if ((payload.CheckIntegrity ? 1 : 0) + (payload.Catalog is null ? 0 : 1) + (payload.Za is null ? 0 : 1) != 1 ||
            payload.Za.HasValue != (paths.SelectedGame == ProjectGame.ZA))
            return SerializeFailure(SwShCustomGiftService.SessionCode,
                "Choose a single Mystery Gift operation for the selected game.", request.RequestId);
        var session = payload.Session is null ? null : EditSessionBridgeMapper.ToCore(payload.Session);
        if (paths.SelectedGame == ProjectGame.ZA)
        {
            if (payload.Za is not { ValueKind: JsonValueKind.Object } za ||
                !za.TryGetProperty("revision", out var revision) || revision.ValueKind != JsonValueKind.String ||
                !za.TryGetProperty("library", out var library))
                throw new JsonException("A Z-A gift library and revision are required.");
            var staged = zaWorkflowService.StageMysteryGifts(paths, session, revision.GetString()!, library.GetRawText());
            return SerializeSuccess(new StageCustomGiftsResponse(LoadZaGifts(paths), EditSessionBridgeMapper.ToDto(staged.Session),
                staged.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()), request.RequestId);
        }
        var result = payload.Catalog is { } catalog
            ? customGiftService.Stage(paths, ToCore(catalog), session)
            : customGiftService.StageIntegrityRepair(paths, session);
        return SerializeSuccess(new StageCustomGiftsResponse(ToDto(result.Workflow), EditSessionBridgeMapper.ToDto(result.Session),
            result.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()), request.RequestId);
    }

    private static CustomGiftWorkflowDto ToDto(SwShCustomGiftWorkflow workflow) => new(workflow.CanEdit,
        workflow.InstalledMode, workflow.NeedsRepair, workflow.Catalog is { } catalog ? ToDto(catalog) : null, workflow.EditableFields.Select(field =>
            new GiftPokemonEditableFieldDto(field.Field, field.Label, field.ValueKind, field.MinimumValue, field.MaximumValue,
                field.Options.Select(option => new GiftPokemonEditableFieldOptionDto(option.Value, option.Label)).ToArray())).ToArray(),
        workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
    private static CustomGiftCatalogDto ToDto(SwShCustomGiftCatalog catalog) => new(catalog.Version, catalog.Mode, catalog.NextClaimId,
        catalog.CodeGifts.Select(gift => new CodeGiftDto(gift.ClaimId, gift.Name, gift.Code, gift.OncePerSave, ToDto(gift.Pokemon))).ToArray(),
        catalog.RoyalPools.Select(pool => new RoyalGiftPoolDto(pool.Badges, pool.Pokemon.Select(ToDto).ToArray(),
            pool.Chances ?? SwShCustomGiftCatalogOdds.EqualChances(pool.Pokemon.Count))).ToArray(), catalog.RoyalPerBadge);
    private static CustomGiftPokemonDto ToDto(SwShCustomGiftPokemon p) => new(p.SpeciesId, p.Form, p.Level, p.IsEgg,
        p.HeldItemId, p.BallItemId, p.Ability, p.Nature, p.Gender, p.ShinyLock, p.DynamaxLevel, p.CanGigantamax,
        p.SpecialMoveId, new(p.Ivs.HP, p.Ivs.Attack, p.Ivs.Defense, p.Ivs.SpecialAttack, p.Ivs.SpecialDefense, p.Ivs.Speed),
        p.FlawlessIvCount, p.GenderRatio, p.AbilityMask);
    private static SwShCustomGiftCatalog ToCore(CustomGiftCatalogDto catalog)
    {
        if (catalog is null || catalog.CodeGifts is null || catalog.RoyalPools is null
            || catalog.CodeGifts.Any(gift => gift is null || gift.Pokemon is null || gift.Pokemon.Ivs is null)
            || catalog.RoyalPools.Any(pool => pool is null || pool.Pokemon is null || pool.Chances is null
                || pool.Pokemon.Any(p => p is null || p.Ivs is null)))
            throw new System.Text.Json.JsonException("The custom gift catalog is incomplete.");
        return new(catalog.Version, catalog.Mode, catalog.NextClaimId,
            catalog.CodeGifts.Select(gift => new SwShCodeGift(gift.ClaimId, gift.Name, gift.Code, gift.OncePerSave, ToCore(gift.Pokemon))).ToArray(),
            catalog.RoyalPools.Select(pool => new SwShRoyalGiftPool(pool.Badges, pool.Pokemon.Select(ToCore).ToArray())
                { Chances = pool.Chances }).ToArray()) { RoyalPerBadge = catalog.RoyalPerBadge };
    }
    private static SwShCustomGiftPokemon ToCore(CustomGiftPokemonDto p) => new(p.SpeciesId, p.Form, p.Level, p.IsEgg,
        p.HeldItemId, p.BallItemId, p.Ability, p.Nature, p.Gender, p.ShinyLock, p.DynamaxLevel, p.CanGigantamax,
        p.SpecialMoveId, new(p.Ivs.HP, p.Ivs.Attack, p.Ivs.Defense, p.Ivs.SpecialAttack, p.Ivs.SpecialDefense, p.Ivs.Speed),
        p.FlawlessIvCount) { GenderRatio = p.GenderRatio, AbilityMask = p.AbilityMask };
}
