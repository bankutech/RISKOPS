using RiskOps.Domain.Enums;

namespace RiskOps.Application.Services;

public static class DefaultChecklistTemplates
{
    public sealed record ChecklistPrompt(RiskCategory Category, string Prompt);

    public static IReadOnlyList<ChecklistPrompt> GetTemplate(InspectionType type) => type switch
    {
        InspectionType.Impairment =>
        [
            new(RiskCategory.FireProtection, "Confirm formal fire-protection impairment tag/permit is issued and posted at affected control valve."),
            new(RiskCategory.FireProtection, "Verify temporary fire watch patrol schedule and portable extinguisher staging in impaired zone."),
            new(RiskCategory.EmergencyPreparedness, "Confirm hot-work activities are suspended across the impaired fire zone."),
            new(RiskCategory.HumanElement, "Verify plant emergency response team and local fire department notification (if required) is logged."),
            new(RiskCategory.FireProtection, "Verify restoration ETA, spare parts readiness, and post-restoration full-flow/valve-lock check plan.")
        ],
        InspectionType.NaturalHazardReadiness =>
        [
            new(RiskCategory.NaturalHazard, "Inspect roof perimeter flashing, drainage scuppers, and rooftop equipment anchorage for windstorm readiness."),
            new(RiskCategory.WaterDamage, "Verify stormwater pumps, backflow preventers, and flood barrier deployment kits are tested and accessible."),
            new(RiskCategory.ElectricalHazard, "Confirm critical switchgear and emergency generators are elevated above historical flood plain or protected."),
            new(RiskCategory.StructuralIntegrity, "Inspect high-bay racking seismic bracing, overhead cranes, and utility pipe hangers."),
            new(RiskCategory.EmergencyPreparedness, "Confirm seasonal severe-weather action plan and emergency communication tree are current.")
        ],
        _ =>
        [
            new(RiskCategory.FireProtection, "Inspect sprinkler control valves (locked/supervised open), pressure gauges, and riser room clearances."),
            new(RiskCategory.FireProtection, "Verify fire pump controller status, recent churn/flow test log, and diesel tank fuel level."),
            new(RiskCategory.FireProtection, "Check fire doors, fire-wall penetrations, and firestop seals for integrity and unobstructed closure."),
            new(RiskCategory.ElectricalHazard, "Review switchgear/transformer infrared thermography status and panel working clearance (minimum 1m)."),
            new(RiskCategory.StorageHazard, "Check rack storage heights against sprinkler deflector clearance (minimum 450mm / 18 in)."),
            new(RiskCategory.StorageHazard, "Verify flammable/combustible liquids are stored in approved grounded cabinets with secondary containment."),
            new(RiskCategory.WaterDamage, "Inspect water storage tank level indicators, isolation valves, and overhead piping for corrosion/leaks."),
            new(RiskCategory.EquipmentBreakdown, "Review preventive maintenance logs and vibration/oil-analysis indicators for critical machinery."),
            new(RiskCategory.EmergencyPreparedness, "Verify emergency lighting, exit signage, assembly points, and ERT drill currency."),
            new(RiskCategory.HumanElement, "Evaluate housekeeping, combustible waste control, and active hot-work permit compliance.")
        ]
    };
}
