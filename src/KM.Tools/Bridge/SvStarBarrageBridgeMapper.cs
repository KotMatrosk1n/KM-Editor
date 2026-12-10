// SPDX-License-Identifier: GPL-3.0-only

using KM.Api.StarBarrage;
using KM.Api.Workflows;
using KM.SV.StarBarrage;
using KM.SV.Workflows;

namespace KM.Tools.Bridge;

internal static class SvStarBarrageBridgeMapper
{
    public static StarBarrageWorkflowDto ToDto(SvStarBarrageWorkflow workflow) => new(
        new WorkflowSummaryDto(workflow.Summary.Id, workflow.Summary.Label, workflow.Summary.Description,
            workflow.Summary.Availability switch
            {
                SvWorkflowAvailability.Available => WorkflowAvailabilityDto.Available,
                SvWorkflowAvailability.ReadOnly => WorkflowAvailabilityDto.ReadOnly,
                _ => WorkflowAvailabilityDto.Disabled,
            }, workflow.Summary.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray()),
        workflow.SourceRevision,
        workflow.Rows.Select(row => new StarBarrageRowDto(row.Id, row.Squad, row.Rematch,
            row.Pokemon.SpeciesId, row.Pokemon.FormId, row.SlotCount)).ToArray(),
        workflow.Options.Select(option => new StarBarrageOptionDto(option.SpeciesId, option.FormId,
            option.SpeciesLabel, option.FormLabel)).ToArray(),
        workflow.Diagnostics.Select(ProjectBridgeMapper.ToDto).ToArray());
}

