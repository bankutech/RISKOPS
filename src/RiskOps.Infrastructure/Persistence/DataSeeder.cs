using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RiskOps.Application.Common;
using RiskOps.Domain.Entities;
using RiskOps.Domain.Enums;
using RiskOps.Domain.Services;
using RiskOps.Domain.Workflows;
using RiskOps.Infrastructure.Identity;

namespace RiskOps.Infrastructure.Persistence;

/// <summary>
/// Idempotent sample/demo data seeder creating two fictional organizations
/// (Apex Industrial Holdings &amp; Meridian Logistics Group) so multi-tenant isolation,
/// resource-level RBAC, historical trend analytics, and workflow states are verifiable end-to-end.
/// </summary>
public sealed class DataSeeder
{
    private readonly RiskOpsDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly SeedOptions _seedOptions;
    private readonly ILogger<DataSeeder> _logger;

    public DataSeeder(
        RiskOpsDbContext db,
        UserManager<ApplicationUser> userManager,
        RoleManager<ApplicationRole> roleManager,
        IOptions<SeedOptions> seedOptions,
        ILogger<DataSeeder> logger)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
        _seedOptions = seedOptions.Value;
        _logger = logger;
    }

    public async Task SeedRolesAsync(CancellationToken cancellationToken = default)
    {
        var roleDescriptions = new Dictionary<string, string>
        {
            [RoleNames.Administrator] = "Full organization administration, users, roles, facilities, scoring settings, and audit logs.",
            [RoleNames.RiskEngineer] = "Conducts inspections, records and assesses risks, recommends and verifies corrective actions.",
            [RoleNames.FacilityManager] = "Manages assigned facilities, monitors risks, assigns corrective actions, and reviews reports.",
            [RoleNames.MaintenanceEngineer] = "Executes assigned corrective actions, uploads completion evidence, and submits for verification.",
            [RoleNames.Management] = "Read-only executive dashboards, facility comparisons, analytics, and management reports."
        };

        foreach (var roleName in RoleNames.All)
        {
            if (!await _roleManager.RoleExistsAsync(roleName))
            {
                await _roleManager.CreateAsync(new ApplicationRole
                {
                    Name = roleName,
                    Description = roleDescriptions[roleName]
                });
            }
        }
    }

    public async Task SeedDemoDataAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync(cancellationToken);

        if (!_seedOptions.Enabled)
        {
            _logger.LogInformation("Demo data seeding disabled (Seed:Enabled=false).");
            return;
        }

        if (string.IsNullOrWhiteSpace(_seedOptions.DemoUserPassword))
        {
            _logger.LogWarning("Seed:DemoUserPassword is not configured; skipping demo account creation.");
            return;
        }

        var existing = await _db.Organizations.IgnoreQueryFilters().AnyAsync(cancellationToken);
        if (existing)
        {
            _logger.LogInformation("Organizations already exist; skipping demo seed.");
            return;
        }

        var now = DateTime.UtcNow;
        var pw = _seedOptions.DemoUserPassword;

        // 1. Organizations (two fictional tenants to prove real tenant isolation)
        var apex = new Organization
        {
            Code = "APEX-DEMO",
            Name = "Apex Industrial Holdings (Demo)",
            Industry = "Precision Manufacturing & Cold-Chain Distribution",
            HeadquartersLocation = "Bengaluru, India",
            ContactEmail = "riskops-contact@apexindustrial.demo",
            Description = "Fictional multi-site manufacturing enterprise seeded for educational portfolio demonstration.",
            IsDemoData = true,
            IsActive = true,
            CreatedAt = now.AddMonths(-8)
        };

        var meridian = new Organization
        {
            Code = "MERIDIAN-DEMO",
            Name = "Meridian Logistics Group (Demo)",
            Industry = "Warehousing & Regional Freight Terminals",
            HeadquartersLocation = "Mumbai, India",
            ContactEmail = "ops@meridianlogistics.demo",
            Description = "Secondary fictional organization used to verify multi-tenant data isolation.",
            IsDemoData = true,
            IsActive = true,
            CreatedAt = now.AddMonths(-6)
        };

        _db.Organizations.AddRange(apex, meridian);
        await _db.SaveChangesAsync(cancellationToken);

        // 2. Users (Apex)
        var apexAdmin = await CreateUserAsync(apex.Id, "admin@apexindustrial.demo", "Ananya Deshmukh", "Head of Enterprise Risk", pw, [RoleNames.Administrator]);
        var apexEngineer = await CreateUserAsync(apex.Id, "engineer@apexindustrial.demo", "Rohan Kulkarni", "Senior Loss Prevention Engineer", pw, [RoleNames.RiskEngineer]);
        var apexEngineer2 = await CreateUserAsync(apex.Id, "engineer2@apexindustrial.demo", "Meera Nair", "Fire Protection Engineer", pw, [RoleNames.RiskEngineer]);
        var apexManager = await CreateUserAsync(apex.Id, "manager@apexindustrial.demo", "Vikram Menon", "Regional Facility Manager", pw, [RoleNames.FacilityManager]);
        var apexManager2 = await CreateUserAsync(apex.Id, "manager2@apexindustrial.demo", "Priya Subramanian", "Plant Operations Manager", pw, [RoleNames.FacilityManager]);
        var apexMaint = await CreateUserAsync(apex.Id, "maintenance@apexindustrial.demo", "Karthik Reddy", "Lead Maintenance Engineer", pw, [RoleNames.MaintenanceEngineer]);
        var apexMaint2 = await CreateUserAsync(apex.Id, "maintenance2@apexindustrial.demo", "Siddharth Joshi", "Electrical Maintenance Technician", pw, [RoleNames.MaintenanceEngineer]);
        var apexExec = await CreateUserAsync(apex.Id, "executive@apexindustrial.demo", "Nandini Rao", "VP Operations & Resilience", pw, [RoleNames.Management]);
        _ = apexExec;

        // Secondary org users
        var meridianAdmin = await CreateUserAsync(meridian.Id, "admin@meridianlogistics.demo", "Arjun Malhotra", "Director of Safety", pw, [RoleNames.Administrator]);
        var meridianMaint = await CreateUserAsync(meridian.Id, "maintenance@meridianlogistics.demo", "Deepa Verma", "Facility Maintenance Lead", pw, [RoleNames.MaintenanceEngineer]);

        // 3. Risk Scoring Configurations
        var apexConfigV1 = new RiskScoringConfig
        {
            OrganizationId = apex.Id,
            Version = 1,
            LowMax = 4,
            ModerateMax = 9,
            HighMax = 16,
            CriticalMin = 17,
            LowSlaDays = 90,
            ModerateSlaDays = 60,
            HighSlaDays = 30,
            CriticalSlaDays = 7,
            IsActive = true,
            CreatedById = apexAdmin.Id,
            Notes = "Initial 5×5 likelihood/severity matrix aligned with ISO 31000 qualitative bands.",
            CreatedAt = now.AddMonths(-8)
        };

        var meridianConfigV1 = new RiskScoringConfig
        {
            OrganizationId = meridian.Id,
            Version = 1,
            LowMax = 4,
            ModerateMax = 9,
            HighMax = 16,
            CriticalMin = 17,
            LowSlaDays = 90,
            ModerateSlaDays = 45,
            HighSlaDays = 21,
            CriticalSlaDays = 5,
            IsActive = true,
            CreatedById = meridianAdmin.Id,
            Notes = "Meridian standard logistics scoring profile.",
            CreatedAt = now.AddMonths(-6)
        };

        _db.RiskScoringConfigs.AddRange(apexConfigV1, meridianConfigV1);
        await _db.SaveChangesAsync(cancellationToken);

        // 4. Facilities (Apex: 5 facilities; manager@ is assigned to 3 of 5 to demonstrate resource-level RBAC)
        var facPune = new Facility
        {
            OrganizationId = apex.Id, Code = "FAC-0001", Name = "Pune Automotive Stamping Plant",
            Type = FacilityType.Manufacturing, Status = FacilityStatus.Active,
            AddressLine = "Plot B-14, Chakan Industrial Area Phase II", City = "Pune", StateProvince = "Maharashtra",
            Country = "India", PostalCode = "410501", FloorAreaSqMeters = 28500m, YearBuilt = 2016, OccupantCount = 420,
            PrimaryOperations = "High-tonnage hydraulic stamping, robotic welding cells, and paint-prep lines.",
            CreatedAt = now.AddMonths(-8)
        };
        var facChennai = new Facility
        {
            OrganizationId = apex.Id, Code = "FAC-0002", Name = "Chennai Cold-Chain Distribution Center",
            Type = FacilityType.ColdChain, Status = FacilityStatus.Active,
            AddressLine = "84 Sriperumbudur Logistics Park", City = "Chennai", StateProvince = "Tamil Nadu",
            Country = "India", PostalCode = "602105", FloorAreaSqMeters = 19200m, YearBuilt = 2019, OccupantCount = 165,
            PrimaryOperations = "Temperature-controlled high-bay racking with ammonia refrigeration plant.",
            CreatedAt = now.AddMonths(-8)
        };
        var facBlr = new Facility
        {
            OrganizationId = apex.Id, Code = "FAC-0003", Name = "Bengaluru Electronics Assembly Hub",
            Type = FacilityType.Manufacturing, Status = FacilityStatus.Active,
            AddressLine = "215 Peenya Industrial Estate 3rd Stage", City = "Bengaluru", StateProvince = "Karnataka",
            Country = "India", PostalCode = "560058", FloorAreaSqMeters = 14800m, YearBuilt = 2020, OccupantCount = 310,
            PrimaryOperations = "SMT assembly lines, ESD cleanrooms, and lithium-ion battery staging.",
            CreatedAt = now.AddMonths(-7)
        };
        var facAhd = new Facility
        {
            OrganizationId = apex.Id, Code = "FAC-0004", Name = "Ahmedabad Specialty Chemical Depot",
            Type = FacilityType.ChemicalStorage, Status = FacilityStatus.Active,
            AddressLine = "GIDC Estate Sector 4, Vatva", City = "Ahmedabad", StateProvince = "Gujarat",
            Country = "India", PostalCode = "382445", FloorAreaSqMeters = 11400m, YearBuilt = 2014, OccupantCount = 92,
            PrimaryOperations = "Drummed solvent storage, tank farm transfer bays, and blending operations.",
            CreatedAt = now.AddMonths(-7)
        };
        var facHyd = new Facility
        {
            OrganizationId = apex.Id, Code = "FAC-0005", Name = "Hyderabad Data & Utilities Annex",
            Type = FacilityType.DataCenter, Status = FacilityStatus.UnderMaintenance,
            AddressLine = "HITEC Utility Corridor Block C", City = "Hyderabad", StateProvince = "Telangana",
            Country = "India", PostalCode = "500081", FloorAreaSqMeters = 6900m, YearBuilt = 2021, OccupantCount = 48,
            PrimaryOperations = "Regional ERP compute hall, redundant UPS arrays, and standby diesel generation.",
            CreatedAt = now.AddMonths(-6)
        };

        // Meridian facilities (isolated tenant)
        var merBhi = new Facility
        {
            OrganizationId = meridian.Id, Code = "FAC-0001", Name = "Bhiwandi Freight Consolidation Hub",
            Type = FacilityType.LogisticsHub, Status = FacilityStatus.Active,
            AddressLine = "NH-3 Logistics Corridor, Unit 9", City = "Bhiwandi", StateProvince = "Maharashtra",
            Country = "India", PostalCode = "421302", FloorAreaSqMeters = 22000m, YearBuilt = 2018, OccupantCount = 190,
            PrimaryOperations = "Cross-dock parcel sorting and ambient pallet warehousing.",
            CreatedAt = now.AddMonths(-6)
        };
        var merNoida = new Facility
        {
            OrganizationId = meridian.Id, Code = "FAC-0002", Name = "Noida Automated Fulfillment Depot",
            Type = FacilityType.Warehouse, Status = FacilityStatus.Active,
            AddressLine = "Sector 140 Industrial Zone", City = "Noida", StateProvince = "Uttar Pradesh",
            Country = "India", PostalCode = "201305", FloorAreaSqMeters = 16500m, YearBuilt = 2022, OccupantCount = 140,
            PrimaryOperations = "AS/RS automated tote retrieval and outbound truck docks.",
            CreatedAt = now.AddMonths(-5)
        };

        _db.Facilities.AddRange(facPune, facChennai, facBlr, facAhd, facHyd, merBhi, merNoida);
        await _db.SaveChangesAsync(cancellationToken);

        // Assign Facility Managers (apexManager -> Pune, Chennai, Bengaluru ONLY; apexManager2 -> Ahmedabad, Hyderabad)
        _db.FacilityManagers.AddRange(
            new FacilityManager { OrganizationId = apex.Id, FacilityId = facPune.Id, UserId = apexManager.Id, AssignedAt = now.AddMonths(-7) },
            new FacilityManager { OrganizationId = apex.Id, FacilityId = facChennai.Id, UserId = apexManager.Id, AssignedAt = now.AddMonths(-7) },
            new FacilityManager { OrganizationId = apex.Id, FacilityId = facBlr.Id, UserId = apexManager.Id, AssignedAt = now.AddMonths(-7) },
            new FacilityManager { OrganizationId = apex.Id, FacilityId = facAhd.Id, UserId = apexManager2.Id, AssignedAt = now.AddMonths(-7) },
            new FacilityManager { OrganizationId = apex.Id, FacilityId = facHyd.Id, UserId = apexManager2.Id, AssignedAt = now.AddMonths(-6) }
        );

        // 5. Assets across all 7 categories
        Asset MkAsset(Guid orgId, Guid facId, string tag, string name, AssetCategory cat, AssetStatus st, AssetCriticality crit, string mfg, string loc, int yearsOld) =>
            new()
            {
                OrganizationId = orgId, FacilityId = facId, AssetTag = tag, Name = name,
                Category = cat, Status = st, Criticality = crit, Manufacturer = mfg,
                LocationWithinFacility = loc, InstalledAt = now.AddYears(-yearsOld),
                LastMaintenanceAt = now.AddDays(-28 - (yearsOld * 5)),
                NextMaintenanceAt = now.AddDays(30 + (yearsOld * 7)),
                CreatedAt = now.AddMonths(-6)
            };

        var assets = new[]
        {
            // Pune (6)
            MkAsset(apex.Id, facPune.Id, "AST-0001", "Main HT Switchgear Panel 11kV", AssetCategory.ElectricalInfrastructure, AssetStatus.Degraded, AssetCriticality.MissionCritical, "Schneider Electric", "Substation Room A", 9),
            MkAsset(apex.Id, facPune.Id, "AST-0002", "Diesel Fire Pump Set (2000 GPM)", AssetCategory.FireProtection, AssetStatus.Operational, AssetCriticality.MissionCritical, "Kirloskar", "Fire Pump House", 7),
            MkAsset(apex.Id, facPune.Id, "AST-0003", "1600T Hydraulic Stamping Press #2", AssetCategory.IndustrialMachinery, AssetStatus.Operational, AssetCriticality.High, "Schuler", "Press Bay 2", 8),
            MkAsset(apex.Id, facPune.Id, "AST-0004", "Above-Ground Fire Water Storage Tank", AssetCategory.WaterInfrastructure, AssetStatus.Operational, AssetCriticality.MissionCritical, "ZinCo", "South Yard", 9),
            MkAsset(apex.Id, facPune.Id, "AST-0005", "Flammable Coatings Dispensing Room", AssetCategory.StorageFacility, AssetStatus.Degraded, AssetCriticality.High, "Justrite", "Paint Prep Zone", 6),
            MkAsset(apex.Id, facPune.Id, "AST-0006", "Emergency Voice Evac & PA Panel", AssetCategory.EmergencySystem, AssetStatus.Operational, AssetCriticality.High, "Honeywell", "Security Gate Control", 5),

            // Chennai (5)
            MkAsset(apex.Id, facChennai.Id, "AST-0007", "Dry-Pipe ESFR Sprinkler Riser #1", AssetCategory.FireProtection, AssetStatus.UnderMaintenance, AssetCriticality.MissionCritical, "Tyco", "Cold Vault North", 6),
            MkAsset(apex.Id, facChennai.Id, "AST-0008", "Ammonia Screw Compressor Rack", AssetCategory.IndustrialMachinery, AssetStatus.Operational, AssetCriticality.MissionCritical, "GEA", "Engine Room", 5),
            MkAsset(apex.Id, facChennai.Id, "AST-0009", "Insulated Roof Deck & Parapet", AssetCategory.BuildingInfrastructure, AssetStatus.Degraded, AssetCriticality.High, "Kingspan", "Main Hall Roof", 6),
            MkAsset(apex.Id, facChennai.Id, "AST-0010", "Stormwater Retention Pump Station", AssetCategory.WaterInfrastructure, AssetStatus.Operational, AssetCriticality.High, "Grundfos", "East Drainage Basin", 4),
            MkAsset(apex.Id, facChennai.Id, "AST-0011", "Emergency Gas Detection & Scrubber", AssetCategory.EmergencySystem, AssetStatus.Operational, AssetCriticality.MissionCritical, "Draeger", "Ammonia Engine Room", 5),

            // Bengaluru (5)
            MkAsset(apex.Id, facBlr.Id, "AST-0012", "Lithium-Ion Cell Staging Cage", AssetCategory.StorageFacility, AssetStatus.Degraded, AssetCriticality.MissionCritical, "Custom Engineered", "Warehouse Bay B", 3),
            MkAsset(apex.Id, facBlr.Id, "AST-0013", "Clean-Agent FM-200 Suppression Bank", AssetCategory.FireProtection, AssetStatus.Operational, AssetCriticality.MissionCritical, "Kidde", "SMT Control Mezzanine", 4),
            MkAsset(apex.Id, facBlr.Id, "AST-0014", "UPS Distribution Busway 400V", AssetCategory.ElectricalInfrastructure, AssetStatus.Operational, AssetCriticality.High, "Eaton", "Electrical Gallery", 4),
            MkAsset(apex.Id, facBlr.Id, "AST-0015", "Pick-and-Place SMT Line 3", AssetCategory.IndustrialMachinery, AssetStatus.Operational, AssetCriticality.High, "ASMPT", "Cleanroom Hall 1", 3),
            MkAsset(apex.Id, facBlr.Id, "AST-0016", "Structural Mezzanine Fire Barrier", AssetCategory.BuildingInfrastructure, AssetStatus.Operational, AssetCriticality.Medium, "L&T Construction", "Assembly Hall", 5),

            // Ahmedabad (5)
            MkAsset(apex.Id, facAhd.Id, "AST-0017", "AFFF Foam Proportioning Skid", AssetCategory.FireProtection, AssetStatus.Degraded, AssetCriticality.MissionCritical, "Ansul", "Tank Farm Perimeter", 11),
            MkAsset(apex.Id, facAhd.Id, "AST-0018", "Solvent Tank Farm Secondary Bund", AssetCategory.StorageFacility, AssetStatus.Degraded, AssetCriticality.MissionCritical, "Custom Concrete", "North Tank Yard", 11),
            MkAsset(apex.Id, facAhd.Id, "AST-0019", "Explosion-Proof Transfer Pump #4", AssetCategory.IndustrialMachinery, AssetStatus.UnderMaintenance, AssetCriticality.High, "KSB", "Bay C Unloading", 8),
            MkAsset(apex.Id, facAhd.Id, "AST-0020", "Static Grounding & Bonding Interlock", AssetCategory.ElectricalInfrastructure, AssetStatus.Operational, AssetCriticality.High, "Newson Gale", "Solvent Dispensing", 7),
            MkAsset(apex.Id, facAhd.Id, "AST-0021", "Deluge Hydrant Ring Main", AssetCategory.WaterInfrastructure, AssetStatus.Operational, AssetCriticality.MissionCritical, "Viking", "Site Perimeter", 10),

            // Hyderabad (5)
            MkAsset(apex.Id, facHyd.Id, "AST-0022", "1.5 MVA Standby Diesel Generator", AssetCategory.ElectricalInfrastructure, AssetStatus.Operational, AssetCriticality.MissionCritical, "Cummins", "Generator Yard", 4),
            MkAsset(apex.Id, facHyd.Id, "AST-0023", "NOVEC-1230 Server Hall Suppression", AssetCategory.FireProtection, AssetStatus.Operational, AssetCriticality.MissionCritical, "Siemens", "Data Hall 1", 4),
            MkAsset(apex.Id, facHyd.Id, "AST-0024", "Chilled Water Buffer Loop", AssetCategory.WaterInfrastructure, AssetStatus.Degraded, AssetCriticality.High, "Trane", "Mechanical Plant", 4),
            MkAsset(apex.Id, facHyd.Id, "AST-0025", "UPS Battery Bank VRLA-B", AssetCategory.EmergencySystem, AssetStatus.OutOfService, AssetCriticality.MissionCritical, "Vertiv", "Battery Room 2", 4),
            MkAsset(apex.Id, facHyd.Id, "AST-0026", "Raised Floor Structural Pedestals", AssetCategory.BuildingInfrastructure, AssetStatus.Operational, AssetCriticality.Medium, "Kingspan", "Data Hall 1", 4),

            // Meridian isolated tenant assets (4)
            MkAsset(meridian.Id, merBhi.Id, "AST-0001", "Warehouse ESFR Sprinkler Riser", AssetCategory.FireProtection, AssetStatus.Operational, AssetCriticality.MissionCritical, "Reliable", "Riser Room West", 6),
            MkAsset(meridian.Id, merBhi.Id, "AST-0002", "Cross-Dock Electric Forklift Chargers", AssetCategory.ElectricalInfrastructure, AssetStatus.Degraded, AssetCriticality.High, "Delta-Q", "Dock Bay 12", 5),
            MkAsset(meridian.Id, merNoida.Id, "AST-0003", "AS/RS Vertical Lift Shuttle", AssetCategory.IndustrialMachinery, AssetStatus.Operational, AssetCriticality.High, "Dematic", "Aisle 4", 3),
            MkAsset(meridian.Id, merNoida.Id, "AST-0004", "Emergency Backup Lighting Array", AssetCategory.EmergencySystem, AssetStatus.Operational, AssetCriticality.Medium, "Philips", "Perimeter Exits", 3)
        };

        _db.Assets.AddRange(assets);
        await _db.SaveChangesAsync(cancellationToken);

        // Maintenance records on select assets
        _db.AssetMaintenanceRecords.AddRange(
            new AssetMaintenanceRecord
            {
                OrganizationId = apex.Id, AssetId = assets[0].Id, PerformedByUserId = apexMaint2.Id,
                PerformedAt = now.AddDays(-24), MaintenanceType = "Infrared Thermography Scan",
                Summary = "Elevated thermal delta (+34°C) detected on Feeder Breaker #3 busbar termination.",
                Outcome = MaintenanceOutcome.RepairsRequired, NextDueAt = now.AddDays(7), WorkOrderReference = "WO-2026-4412"
            },
            new AssetMaintenanceRecord
            {
                OrganizationId = apex.Id, AssetId = assets[1].Id, PerformedByUserId = apexMaint.Id,
                PerformedAt = now.AddDays(-14), MaintenanceType = "Weekly Churn & Controller Test",
                Summary = "Auto-start verified within 6 seconds; battery float voltage and diesel tank at 94%.",
                Outcome = MaintenanceOutcome.Passed, NextDueAt = now.AddDays(7), WorkOrderReference = "WO-2026-4501"
            },
            new AssetMaintenanceRecord
            {
                OrganizationId = apex.Id, AssetId = assets[16].Id, PerformedByUserId = apexMaint.Id,
                PerformedAt = now.AddDays(-35), MaintenanceType = "Foam Concentrate Lab & Proportioning Test",
                Summary = "Proportioning ratio measured at 2.1% vs required 3.0%; valve seat wear suspected.",
                Outcome = MaintenanceOutcome.RepairsRequired, NextDueAt = now.AddDays(5), WorkOrderReference = "WO-2026-4320"
            },
            new AssetMaintenanceRecord
            {
                OrganizationId = apex.Id, AssetId = assets[24].Id, PerformedByUserId = apexMaint2.Id,
                PerformedAt = now.AddDays(-9), MaintenanceType = "Impedance & Thermal Load Check",
                Summary = "Three cells in String B exhibiting swelling and high internal resistance; bank isolated.",
                Outcome = MaintenanceOutcome.RepairsRequired, NextDueAt = now.AddDays(3), WorkOrderReference = "WO-2026-4588"
            }
        );

        // 6. Inspections across ALL lifecycle states
        var inspections = new List<Inspection>
        {
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0001", FacilityId = facPune.Id,
                LeadInspectorId = apexEngineer.Id, ReviewedById = apexEngineer2.Id,
                Title = "Q3 Fire Protection & Electrical Thermography Survey", Type = InspectionType.Scheduled,
                Status = InspectionStatus.Approved, ScheduledDate = now.AddMonths(-5),
                StartedAt = now.AddMonths(-5), SubmittedAt = now.AddMonths(-5).AddDays(2),
                ReviewedAt = now.AddMonths(-5).AddDays(4), ApprovedAt = now.AddMonths(-5).AddDays(5),
                ScopeSummary = "Annual baseline covering substation switchgear, pump house, paint prep, and water yard.",
                SummaryNotes = "Overall fire pump readiness good; HT switchgear thermal hotspot requires urgent intervention.",
                ReviewNotes = "Approved. Follow up on RSK-2026-0001 and RSK-2026-0002 within 30 days."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0002", FacilityId = facAhd.Id,
                LeadInspectorId = apexEngineer2.Id, ReviewedById = apexEngineer.Id,
                Title = "Solvent Tank Farm Containment & Foam Audit", Type = InspectionType.Scheduled,
                Status = InspectionStatus.Approved, ScheduledDate = now.AddMonths(-4),
                StartedAt = now.AddMonths(-4), SubmittedAt = now.AddMonths(-4).AddDays(1),
                ReviewedAt = now.AddMonths(-4).AddDays(3), ApprovedAt = now.AddMonths(-4).AddDays(4),
                ScopeSummary = "Secondary bund integrity, foam proportioning skid, bonding interlocks, and deluge ring main.",
                SummaryNotes = "Concrete cracks observed near north bund joint; foam proportioning below spec.",
                ReviewNotes = "Approved with high-priority remediation actions issued."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0003", FacilityId = facChennai.Id,
                LeadInspectorId = apexEngineer.Id, ReviewedById = apexEngineer2.Id,
                Title = "Pre-Monsoon Windstorm & Drainage Readiness", Type = InspectionType.NaturalHazardReadiness,
                Status = InspectionStatus.Approved, ScheduledDate = now.AddMonths(-3),
                StartedAt = now.AddMonths(-3), SubmittedAt = now.AddMonths(-3).AddDays(1),
                ReviewedAt = now.AddMonths(-3).AddDays(2), ApprovedAt = now.AddMonths(-3).AddDays(3),
                ScopeSummary = "Roof perimeter flashing, scuppers, stormwater pumps, and ammonia engine room safety.",
                SummaryNotes = "Loose parapet coping along north-east quadrant; stormwater pumps passed load test.",
                ReviewNotes = "Approved."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0004", FacilityId = facBlr.Id,
                LeadInspectorId = apexEngineer2.Id, ReviewedById = apexEngineer.Id,
                Title = "Lithium-Ion Battery Storage Hazard Review", Type = InspectionType.AdHoc,
                Status = InspectionStatus.Approved, ScheduledDate = now.AddMonths(-2),
                StartedAt = now.AddMonths(-2), SubmittedAt = now.AddMonths(-2).AddDays(2),
                ReviewedAt = now.AddMonths(-2).AddDays(3), ApprovedAt = now.AddMonths(-2).AddDays(4),
                ScopeSummary = "Cell staging density, thermal runaway separation, suppression compatibility, and housekeeping.",
                SummaryNotes = "Battery pallets exceed designated staging footprint and encroach on sprinkler clearances.",
                ReviewNotes = "Approved. Re-inspect within 60 days."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0005", FacilityId = facHyd.Id,
                LeadInspectorId = apexEngineer.Id,
                Title = "UPS Battery Bank Impairment Verification", Type = InspectionType.Impairment,
                Status = InspectionStatus.UnderReview, ScheduledDate = now.AddDays(-18),
                StartedAt = now.AddDays(-18), SubmittedAt = now.AddDays(-16), ReviewedAt = now.AddDays(-14),
                ScopeSummary = "Battery Room 2 isolation, temporary load redundancy, and chilled water leak mitigation.",
                SummaryNotes = "String B isolated cleanly; temporary redundancy reduces outage margin until cells replaced."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0006", FacilityId = facChennai.Id,
                LeadInspectorId = apexEngineer2.Id,
                Title = "ESFR Riser #1 Valve Maintenance Follow-Up", Type = InspectionType.FollowUp,
                Status = InspectionStatus.Submitted, ScheduledDate = now.AddDays(-9),
                StartedAt = now.AddDays(-9), SubmittedAt = now.AddDays(-6),
                ScopeSummary = "Verify impairment permit compliance during riser dry-valve rebuild.",
                SummaryNotes = "Fire watch active; restoration delayed awaiting gasket kit delivery."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0007", FacilityId = facPune.Id,
                LeadInspectorId = apexEngineer.Id,
                Title = "Hot-Work & Combustible Dust Spot Check", Type = InspectionType.AdHoc,
                Status = InspectionStatus.InProgress, ScheduledDate = now.AddDays(-2),
                StartedAt = now.AddDays(-2),
                ScopeSummary = "Weld-cell curtains, permit logs, grinding sparks, and paint booth ventilation filters."
            },
            new()
            {
                OrganizationId = apex.Id, InspectionNumber = "INS-2026-0008", FacilityId = facBlr.Id,
                LeadInspectorId = apexEngineer.Id,
                Title = "Q1 Scheduled Cleanroom & Electrical Audit", Type = InspectionType.Scheduled,
                Status = InspectionStatus.Draft, ScheduledDate = now.AddDays(12),
                ScopeSummary = "Upcoming quarterly verification of FM-200 cylinders, busways, and ESD grounding."
            },
            // Meridian isolated inspection
            new()
            {
                OrganizationId = meridian.Id, InspectionNumber = "INS-2026-0001", FacilityId = merBhi.Id,
                LeadInspectorId = meridianAdmin.Id,
                Title = "Quarterly Freight Terminal Walkthrough", Type = InspectionType.Scheduled,
                Status = InspectionStatus.Approved, ScheduledDate = now.AddMonths(-2),
                StartedAt = now.AddMonths(-2), SubmittedAt = now.AddMonths(-2).AddDays(1),
                ApprovedAt = now.AddMonths(-2).AddDays(2),
                ScopeSummary = "Forklift charging bay and ESFR riser clearance verification."
            }
        };

        _db.Inspections.AddRange(inspections);
        await _db.SaveChangesAsync(cancellationToken);

        // Link inspection assets & sample checklist items
        _db.InspectionAssets.AddRange(
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[0].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[1].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[4].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[1].Id, AssetId = assets[16].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[1].Id, AssetId = assets[17].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[2].Id, AssetId = assets[8].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[2].Id, AssetId = assets[9].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[3].Id, AssetId = assets[11].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[4].Id, AssetId = assets[24].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[4].Id, AssetId = assets[23].Id },
            new InspectionAsset { OrganizationId = apex.Id, InspectionId = inspections[5].Id, AssetId = assets[6].Id }
        );

        _db.InspectionItems.AddRange(
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[0].Id, Category = RiskCategory.ElectricalHazard, Prompt = "Infrared thermography anomalies within acceptable temperature delta (<15°C).", Response = InspectionItemResponse.Fail, ObservationNotes = "Feeder Breaker #3 measured +34°C above ambient reference phase.", SortOrder = 1 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[1].Id, Category = RiskCategory.FireProtection, Prompt = "Fire pump controller auto-start and weekly churn test log verified.", Response = InspectionItemResponse.Pass, ObservationNotes = "Logs complete; pump started within 6s.", SortOrder = 2 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[0].Id, AssetId = assets[4].Id, Category = RiskCategory.StorageHazard, Prompt = "Flammable coatings grounded with intact drum bonding straps.", Response = InspectionItemResponse.ObservationNeeded, ObservationNotes = "Two dispensing drums missing dedicated grounding clips.", SortOrder = 3 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[1].Id, AssetId = assets[16].Id, Category = RiskCategory.FireProtection, Prompt = "Foam proportioning system tested within 2.8–3.2% specification.", Response = InspectionItemResponse.Fail, ObservationNotes = "Measured 2.1% ratio during flow test.", SortOrder = 1 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[1].Id, AssetId = assets[17].Id, Category = RiskCategory.StorageHazard, Prompt = "Secondary containment bund free of structural cracks and standing liquid.", Response = InspectionItemResponse.Fail, ObservationNotes = "Hairline expansion joint crack ~1.8m along north wall.", SortOrder = 2 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[2].Id, AssetId = assets[8].Id, Category = RiskCategory.NaturalHazard, Prompt = "Roof edge coping and parapet fasteners secure against high wind uplift.", Response = InspectionItemResponse.Fail, ObservationNotes = "NE parapet coping lifted ~12mm on three consecutive anchors.", SortOrder = 1 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[3].Id, AssetId = assets[11].Id, Category = RiskCategory.StorageHazard, Prompt = "Minimum 450mm sprinkler deflector clearance maintained over stacked cells.", Response = InspectionItemResponse.Fail, ObservationNotes = "Upper pallet row within 210mm of sprinkler deflectors.", SortOrder = 1 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[4].Id, AssetId = assets[24].Id, Category = RiskCategory.ElectricalHazard, Prompt = "UPS redundant battery string operational capacity verified.", Response = InspectionItemResponse.Fail, ObservationNotes = "String B isolated due to three swollen VRLA cells.", SortOrder = 1 },
            new InspectionItem { OrganizationId = apex.Id, InspectionId = inspections[5].Id, AssetId = assets[6].Id, Category = RiskCategory.FireProtection, Prompt = "Impairment permit active with continuous fire watch documented.", Response = InspectionItemResponse.Pass, ObservationNotes = "Permit #IMP-2026-11 visible; hourly rounds signed.", SortOrder = 1 }
        );

        // 7. Risk Findings (16 Apex + 2 Meridian) with engine-computed scores and append-only assessment history
        var findingSpecs = new[]
        {
            (Code: "RSK-2026-0001", Org: apex.Id, Cfg: apexConfigV1, Fac: facPune.Id, Asset: (Guid?)assets[0].Id, Insp: (Guid?)inspections[0].Id, By: apexEngineer.Id, Title: "Switchgear Feeder Breaker #3 Thermal Hotspot", Cat: RiskCategory.ElectricalHazard, L: 4, S: 5, Status: RiskFindingStatus.InRemediation, DaysAgo: 150, Desc: "Infrared survey identified +34°C abnormal heating at bolted busbar joint inside 11kV main switchgear.", Rec: "De-energize during planned shutdown, torque/replace lugs, and perform follow-up IR verification.", Reassess: (Tuple<int, int, AssessmentType, int, string>?)null),
            (Code: "RSK-2026-0002", Org: apex.Id, Cfg: apexConfigV1, Fac: facPune.Id, Asset: (Guid?)assets[4].Id, Insp: (Guid?)inspections[0].Id, By: apexEngineer.Id, Title: "Missing Bonding Clips in Paint-Prep Dispensing", Cat: RiskCategory.StorageHazard, L: 3, S: 4, Status: RiskFindingStatus.Open, DaysAgo: 145, Desc: "Two flammable solvent transfer drums lacked attached static grounding straps during decanting.", Rec: "Install spring-loaded bonding reels and add pre-shift checklist sign-off.", Reassess: null),
            (Code: "RSK-2026-0003", Org: apex.Id, Cfg: apexConfigV1, Fac: facPune.Id, Asset: (Guid?)assets[2].Id, Insp: (Guid?)inspections[0].Id, By: apexEngineer.Id, Title: "Hydraulic Press Oil Seal Weeping Near Hot Die", Cat: RiskCategory.EquipmentBreakdown, L: 2, S: 4, Status: RiskFindingStatus.Mitigated, DaysAgo: 138, Desc: "Minor hydraulic line weeping observed adjacent to elevated-temperature press manifold.", Rec: "Replace high-pressure braided hose assembly and add drip tray.", Reassess: Tuple.Create(1, 3, AssessmentType.PostMitigation, 45, "Hose assembly replaced and pressure-tested at 1.25× nominal; zero weeping observed.")),
            (Code: "RSK-2026-0004", Org: apex.Id, Cfg: apexConfigV1, Fac: facAhd.Id, Asset: (Guid?)assets[16].Id, Insp: (Guid?)inspections[1].Id, By: apexEngineer2.Id, Title: "AFFF Foam Proportioning Ratio Below Spec", Cat: RiskCategory.FireProtection, L: 4, S: 5, Status: RiskFindingStatus.InRemediation, DaysAgo: 120, Desc: "Lab flow test measured 2.1% foam concentration versus minimum 3.0% design requirement for tank farm fires.", Rec: "Rebuild proportioner valve assembly, flush bladder tank, and repeat third-party flow certification.", Reassess: null),
            (Code: "RSK-2026-0005", Org: apex.Id, Cfg: apexConfigV1, Fac: facAhd.Id, Asset: (Guid?)assets[17].Id, Insp: (Guid?)inspections[1].Id, By: apexEngineer2.Id, Title: "Tank Farm Secondary Bund Joint Cracking", Cat: RiskCategory.ProcessSafety, L: 3, S: 5, Status: RiskFindingStatus.Open, DaysAgo: 118, Desc: "1.8m expansion-joint crack inside north concrete containment wall compromises spill retention integrity.", Rec: "Seal with chemical-resistant elastomeric joint compound and conduct hydrostatic integrity check.", Reassess: null),
            (Code: "RSK-2026-0006", Org: apex.Id, Cfg: apexConfigV1, Fac: facAhd.Id, Asset: (Guid?)assets[18].Id, Insp: (Guid?)inspections[1].Id, By: apexEngineer2.Id, Title: "Transfer Pump #4 Seal Bearing Vibration", Cat: RiskCategory.EquipmentBreakdown, L: 3, S: 3, Status: RiskFindingStatus.InRemediation, DaysAgo: 108, Desc: "Bearing housing vibration reached alert threshold during peak transfer flow.", Rec: "Overhaul mechanical seal and realign motor coupling.", Reassess: null),
            (Code: "RSK-2026-0007", Org: apex.Id, Cfg: apexConfigV1, Fac: facChennai.Id, Asset: (Guid?)assets[8].Id, Insp: (Guid?)inspections[2].Id, By: apexEngineer.Id, Title: "Loose Roof Parapet Coping (Wind Uplift Exposure)", Cat: RiskCategory.NaturalHazard, L: 4, S: 4, Status: RiskFindingStatus.InRemediation, DaysAgo: 92, Desc: "Three parapet coping sections on the northeast corner exhibit fastener pull-out prior to cyclone season.", Rec: "Re-anchor coping with stainless-steel wind-rated cleats and inspect entire perimeter.", Reassess: null),
            (Code: "RSK-2026-0008", Org: apex.Id, Cfg: apexConfigV1, Fac: facChennai.Id, Asset: (Guid?)assets[9].Id, Insp: (Guid?)inspections[2].Id, By: apexEngineer.Id, Title: "Drainage Scupper Leaf Accumulation Risk", Cat: RiskCategory.WaterDamage, L: 2, S: 2, Status: RiskFindingStatus.Closed, DaysAgo: 88, Desc: "Two secondary overflow scuppers partially obstructed by windblown debris.", Rec: "Clear scuppers and implement bi-weekly monsoon cleaning log.", Reassess: Tuple.Create(1, 2, AssessmentType.PostMitigation, 60, "Cleared and mesh guards fitted; verified clear during subsequent site walk.")),
            (Code: "RSK-2026-0009", Org: apex.Id, Cfg: apexConfigV1, Fac: facBlr.Id, Asset: (Guid?)assets[11].Id, Insp: (Guid?)inspections[3].Id, By: apexEngineer2.Id, Title: "Lithium-Ion Staging Encroaching Sprinkler Clearance", Cat: RiskCategory.FireProtection, L: 5, S: 4, Status: RiskFindingStatus.InRemediation, DaysAgo: 62, Desc: "Stacked battery cell cartons measured 210mm below sprinkler deflectors vs 450mm minimum clearance.", Rec: "Enforce floor striping, max stack height markers, and relocate overflow pallets to rated cage.", Reassess: null),
            (Code: "RSK-2026-0010", Org: apex.Id, Cfg: apexConfigV1, Fac: facBlr.Id, Asset: (Guid?)assets[13].Id, Insp: (Guid?)inspections[3].Id, By: apexEngineer2.Id, Title: "Obstructed Working Clearance at 400V Busway", Cat: RiskCategory.ElectricalHazard, L: 3, S: 2, Status: RiskFindingStatus.Mitigated, DaysAgo: 58, Desc: "Spare cardboard cartons stored within 0.6m of electrical distribution panel doors.", Rec: "Clear aisle immediately and paint high-visibility 1m keep-clear floor hatching.", Reassess: Tuple.Create(1, 2, AssessmentType.PostMitigation, 30, "Aisle cleared and floor hatching installed; zero obstructions confirmed.")),
            (Code: "RSK-2026-0011", Org: apex.Id, Cfg: apexConfigV1, Fac: facHyd.Id, Asset: (Guid?)assets[24].Id, Insp: (Guid?)inspections[4].Id, By: apexEngineer.Id, Title: "Single-String UPS Exposure (Battery Bank B Out)", Cat: RiskCategory.ElectricalHazard, L: 4, S: 4, Status: RiskFindingStatus.Open, DaysAgo: 20, Desc: "VRLA String B isolated due to three swollen cells; facility running without N+1 battery redundancy.", Rec: "Expedite replacement battery module installation and verify load bank transfer.", Reassess: null),
            (Code: "RSK-2026-0012", Org: apex.Id, Cfg: apexConfigV1, Fac: facHyd.Id, Asset: (Guid?)assets[23].Id, Insp: (Guid?)inspections[4].Id, By: apexEngineer.Id, Title: "Chilled Water Flange Seepage Above Cable Tray", Cat: RiskCategory.WaterDamage, L: 3, S: 3, Status: RiskFindingStatus.Open, DaysAgo: 18, Desc: "Slow gasket seepage from chilled water buffer loop flange located 1.2m above power trays.", Rec: "Replace flange gasket and fit splash shield diversion tray.", Reassess: null),
            (Code: "RSK-2026-0013", Org: apex.Id, Cfg: apexConfigV1, Fac: facChennai.Id, Asset: (Guid?)assets[6].Id, Insp: (Guid?)inspections[5].Id, By: apexEngineer2.Id, Title: "Prolonged ESFR Dry-Valve Impairment", Cat: RiskCategory.FireProtection, L: 3, S: 5, Status: RiskFindingStatus.InRemediation, DaysAgo: 9, Desc: "Riser #1 valve awaiting replacement gasket kit; temporary impairment controls remain active.", Rec: "Air-freight OEM gasket kit, restore system to supervised open, and log full trip test.", Reassess: null),
            (Code: "RSK-2026-0014", Org: apex.Id, Cfg: apexConfigV1, Fac: facPune.Id, Asset: (Guid?)null, Insp: (Guid?)inspections[6].Id, By: apexEngineer.Id, Title: "Incomplete Hot-Work Post-Watch Sign-Off", Cat: RiskCategory.HumanElement, L: 3, S: 3, Status: RiskFindingStatus.Open, DaysAgo: 3, Desc: "One of five reviewed welding permits lacked the 60-minute post-work fire watch completion signature.", Rec: "Conduct refresher briefing with maintenance contractors and tighten shift supervisor close-out.", Reassess: null),
            (Code: "RSK-2026-0015", Org: apex.Id, Cfg: apexConfigV1, Fac: facBlr.Id, Asset: (Guid?)assets[15].Id, Insp: (Guid?)null, By: apexEngineer.Id, Title: "Unsealed Cable Conduit Through Fire Wall", Cat: RiskCategory.StructuralIntegrity, L: 2, S: 4, Status: RiskFindingStatus.Open, DaysAgo: 38, Desc: "Two newly pulled data conduits penetrate the 2-hour mezzanine fire wall without intumescent sealant.", Rec: "Install UL-listed firestop putty and label penetration.", Reassess: null),
            (Code: "RSK-2026-0016", Org: apex.Id, Cfg: apexConfigV1, Fac: facHyd.Id, Asset: (Guid?)assets[25].Id, Insp: (Guid?)null, By: apexEngineer2.Id, Title: "Minor Pedestal Alignment Drift in Cold Aisle", Cat: RiskCategory.StructuralIntegrity, L: 1, S: 3, Status: RiskFindingStatus.Accepted, DaysAgo: 72, Desc: "Two raised floor tile corners show 2mm deflection under light traffic; within tolerance.", Rec: "Monitor during quarterly structural checks.", Reassess: null),
            // Meridian isolated findings (2)
            (Code: "RSK-2026-0001", Org: meridian.Id, Cfg: meridianConfigV1, Fac: merBhi.Id, Asset: (Guid?)assets[27].Id, Insp: (Guid?)inspections[8].Id, By: meridianAdmin.Id, Title: "Damaged Forklift Charger Cable Insulation", Cat: RiskCategory.ElectricalHazard, L: 3, S: 4, Status: RiskFindingStatus.Open, DaysAgo: 40, Desc: "Two charging leads at Bay 12 show outer sheath abrasion exposing inner conductor jacket.", Rec: "Replace charging cables and install retractable overhead balancers.", Reassess: null),
            (Code: "RSK-2026-0002", Org: meridian.Id, Cfg: meridianConfigV1, Fac: merNoida.Id, Asset: (Guid?)assets[29].Id, Insp: (Guid?)null, By: meridianAdmin.Id, Title: "Delayed Monthly Emergency Lighting Test Log", Cat: RiskCategory.EmergencyPreparedness, L: 2, S: 2, Status: RiskFindingStatus.Open, DaysAgo: 15, Desc: "Exit corridor duration test log 10 days past monthly cycle.", Rec: "Execute 90-minute battery discharge test and update log.", Reassess: null)
        };

        var findings = new List<RiskFinding>();
        foreach (var s in findingSpecs)
        {
            var initial = RiskScoringEngine.Calculate(s.L, s.S, s.Cfg);
            var identifiedAt = now.AddDays(-s.DaysAgo);
            var currentScoreResult = initial;
            var lastAssessed = identifiedAt;

            var rf = new RiskFinding
            {
                OrganizationId = s.Org,
                FindingCode = s.Code,
                FacilityId = s.Fac,
                AssetId = s.Asset,
                InspectionId = s.Insp,
                Title = s.Title,
                Description = s.Desc,
                Category = s.Cat,
                Status = s.Status,
                RecommendedAction = s.Rec,
                IdentifiedAt = identifiedAt,
                IdentifiedById = s.By,
                CreatedAt = identifiedAt
            };

            var initAssessment = new RiskAssessment
            {
                OrganizationId = s.Org,
                RiskFinding = rf,
                RiskScoringConfigId = s.Cfg.Id,
                ScoringConfigVersion = initial.ScoringConfigVersion,
                Type = AssessmentType.Initial,
                Likelihood = initial.Likelihood,
                Severity = initial.Severity,
                CalculatedScore = initial.CalculatedScore,
                RiskLevel = initial.Level,
                Explanation = initial.Explanation,
                Rationale = "Baseline assessment recorded during risk identification.",
                AssessedById = s.By,
                AssessedAt = identifiedAt
            };
            rf.Assessments.Add(initAssessment);

            if (s.Reassess is not null)
            {
                var reDate = now.AddDays(-s.Reassess.Item4);
                currentScoreResult = RiskScoringEngine.Calculate(s.Reassess.Item1, s.Reassess.Item2, s.Cfg);
                lastAssessed = reDate;
                rf.Assessments.Add(new RiskAssessment
                {
                    OrganizationId = s.Org,
                    RiskFinding = rf,
                    RiskScoringConfigId = s.Cfg.Id,
                    ScoringConfigVersion = currentScoreResult.ScoringConfigVersion,
                    Type = s.Reassess.Item3,
                    Likelihood = currentScoreResult.Likelihood,
                    Severity = currentScoreResult.Severity,
                    CalculatedScore = currentScoreResult.CalculatedScore,
                    RiskLevel = currentScoreResult.Level,
                    Explanation = currentScoreResult.Explanation,
                    Rationale = s.Reassess.Item5,
                    AssessedById = s.By,
                    AssessedAt = reDate
                });
            }

            rf.CurrentLikelihood = currentScoreResult.Likelihood;
            rf.CurrentSeverity = currentScoreResult.Severity;
            rf.CurrentScore = currentScoreResult.CalculatedScore;
            rf.CurrentLevel = currentScoreResult.Level;
            rf.CurrentExplanation = currentScoreResult.Explanation;
            rf.ScoringConfigVersion = currentScoreResult.ScoringConfigVersion;
            rf.LastAssessedAt = lastAssessed;

            findings.Add(rf);
        }

        _db.RiskFindings.AddRange(findings);
        await _db.SaveChangesAsync(cancellationToken);

        // 8. Corrective Actions covering every lifecycle state + overdue escalations (T1, T2, T3)
        CorrectiveAction MkAction(string code, RiskFinding rf, string title, string desc, ActionPriority pri, CorrectiveActionStatus st, Guid? assignee, Guid creator, int dueOffsetDays, int progress, int createdDaysAgo, string? completionNotes = null, Guid? verifier = null)
        {
            var due = now.AddDays(dueOffsetDays);
            var isOver = CorrectiveActionWorkflow.IsOverdue(st, due, now);
            var tier = CorrectiveActionWorkflow.CalculateEscalationLevel(st, due, now);
            var act = new CorrectiveAction
            {
                OrganizationId = rf.OrganizationId,
                ActionCode = code,
                FacilityId = rf.FacilityId,
                RiskFindingId = rf.Id,
                Title = title,
                Description = desc,
                Priority = pri,
                Status = st,
                AssignedToUserId = assignee,
                CreatedByUserId = creator,
                VerifiedByUserId = verifier,
                DueDate = due,
                ProgressPercent = progress,
                CompletionNotes = completionNotes,
                IsOverdue = isOver,
                EscalationLevel = tier,
                LastEscalatedAt = tier > 0 ? now.AddDays(-1) : null,
                StartedAt = st is CorrectiveActionStatus.InProgress or CorrectiveActionStatus.PendingVerification or CorrectiveActionStatus.Completed ? now.AddDays(-Math.Max(2, createdDaysAgo - 3)) : null,
                SubmittedForVerificationAt = st is CorrectiveActionStatus.PendingVerification or CorrectiveActionStatus.Completed ? now.AddDays(-2) : null,
                CompletedAt = st == CorrectiveActionStatus.Completed ? now.AddDays(-Math.Max(1, createdDaysAgo / 2)) : null,
                VerifiedAt = st == CorrectiveActionStatus.Completed ? now.AddDays(-Math.Max(1, createdDaysAgo / 2)) : null,
                CreatedAt = now.AddDays(-createdDaysAgo)
            };
            act.History.Add(new ActionHistory
            {
                OrganizationId = rf.OrganizationId,
                FromStatus = null,
                ToStatus = st,
                ChangedByUserId = creator,
                Comment = $"Initial seeded workflow state: {st}.",
                ChangedAt = now.AddDays(-createdDaysAgo)
            });
            return act;
        }

        var actions = new List<CorrectiveAction>
        {
            // Overdue Tier 3 (>14d overdue)
            MkAction("ACT-2026-0001", findings[0], "Torque & Replace HT Busbar Lug #3", "De-energize Substation A, replace degraded termination lug, and complete post-repair IR scan.", ActionPriority.Critical, CorrectiveActionStatus.InProgress, apexMaint2.Id, apexManager.Id, -18, 65, 130),
            MkAction("ACT-2026-0002", findings[3], "Rebuild AFFF Foam Proportioner Valve", "Replace worn diaphragm/seat, calibrate to 3.0%, and complete certified lab test.", ActionPriority.Critical, CorrectiveActionStatus.InProgress, apexMaint.Id, apexManager2.Id, -21, 50, 110),
            // Overdue Tier 2 (8-14d overdue)
            MkAction("ACT-2026-0003", findings[4], "Seal North Containment Bund Joint", "Clean, prime, and fill 1.8m crack with solvent-resistant sealant; log hydrostatic hold.", ActionPriority.High, CorrectiveActionStatus.Assigned, apexMaint.Id, apexManager2.Id, -11, 10, 95),
            // Overdue Tier 1 (1-7d overdue)
            MkAction("ACT-2026-0004", findings[6], "Re-Anchor Northeast Parapet Coping", "Install wind-rated stainless cleats on loose parapet sections before monsoon peak.", ActionPriority.High, CorrectiveActionStatus.InProgress, apexMaint.Id, apexManager.Id, -5, 80, 75),
            // Pending Verification
            MkAction("ACT-2026-0005", findings[8], "Stripe & Cap Lithium-Ion Staging Height", "Paint floor boundary, install 2.1m max-stack markers, relocate excess pallets.", ActionPriority.Critical, CorrectiveActionStatus.PendingVerification, apexMaint.Id, apexManager.Id, 4, 100, 50, "Floor boundary striped, clearance signs hung, and 14 pallets moved to rated bay. Ready for engineering verification."),
            // Completed
            MkAction("ACT-2026-0006", findings[2], "Replace Hydraulic Press Braided Hose", "Swap weeping hose, install drip containment pan, run 4-hour pressure check.", ActionPriority.Medium, CorrectiveActionStatus.Completed, apexMaint.Id, apexManager.Id, -30, 100, 130, "Replaced hose and verified zero leaks under peak stamping pressure.", apexEngineer.Id),
            MkAction("ACT-2026-0007", findings[7], "Clear Roof Drainage Scuppers & Fit Guards", "Remove debris from overflow scuppers and bolt stainless mesh strainers.", ActionPriority.Low, CorrectiveActionStatus.Completed, apexMaint.Id, apexManager.Id, -45, 100, 82, "All scuppers cleared and mesh guards installed.", apexEngineer.Id),
            MkAction("ACT-2026-0008", findings[9], "Establish 1m Electrical Panel Keep-Clear Zone", "Remove stored packaging and paint diagonal safety hatching in front of busway.", ActionPriority.Medium, CorrectiveActionStatus.Completed, apexMaint2.Id, apexManager.Id, -25, 100, 54, "Area cleared and floor hatched.", apexEngineer2.Id),
            // Open / Unassigned / Active
            MkAction("ACT-2026-0009", findings[1], "Install Grounding Reels in Paint-Prep Room", "Mount two retractable static bonding clips with continuity indicator LEDs.", ActionPriority.High, CorrectiveActionStatus.Open, null, apexEngineer.Id, 14, 0, 12),
            MkAction("ACT-2026-0010", findings[5], "Overhaul Transfer Pump #4 Mechanical Seal", "Replace bearing housing seal kit and verify vibration spectrum post-startup.", ActionPriority.Medium, CorrectiveActionStatus.InProgress, apexMaint.Id, apexManager2.Id, 19, 40, 28),
            MkAction("ACT-2026-0011", findings[10], "Replace Swollen VRLA Cells in Battery String B", "Source matched replacement cells, install, equalize charge, and run discharge test.", ActionPriority.Critical, CorrectiveActionStatus.Assigned, apexMaint2.Id, apexManager2.Id, 6, 15, 16),
            MkAction("ACT-2026-0012", findings[11], "Fit Chilled-Water Splash Diversion Tray", "Install gasket kit and angled drip shield above main power cable tray.", ActionPriority.Medium, CorrectiveActionStatus.Open, null, apexEngineer.Id, 25, 0, 14),
            MkAction("ACT-2026-0013", findings[12], "Expedite ESFR Dry-Valve Gasket & Restore", "Air-freight OEM seal kit, complete valve rebuild, run trip test, close impairment tag.", ActionPriority.Critical, CorrectiveActionStatus.InProgress, apexMaint.Id, apexManager.Id, 3, 55, 8),
            MkAction("ACT-2026-0014", findings[14], "Firestop Two Mezzanine Wall Conduits", "Apply UL-listed intumescent sealant and attach penetration tag.", ActionPriority.High, CorrectiveActionStatus.Reopened, apexMaint2.Id, apexManager.Id, 9, 30, 30),
            MkAction("ACT-2026-0015", findings[13], "Contractor Hot-Work Close-Out Briefing", "Deliver mandatory refresher toolbox talk and update shift sign-off log.", ActionPriority.Medium, CorrectiveActionStatus.Assigned, apexMaint.Id, apexManager.Id, 11, 20, 2),
            // Meridian isolated action
            MkAction("ACT-2026-0001", findings[16], "Replace Abraded Forklift Charging Cables", "Replace two damaged leads and install retractable cable balancers at Bay 12.", ActionPriority.High, CorrectiveActionStatus.Assigned, meridianMaint.Id, meridianAdmin.Id, 10, 25, 20)
        };

        // Add realistic comments
        actions[0].Comments.Add(new ActionComment { OrganizationId = apex.Id, AuthorUserId = apexMaint2.Id, Body = "Replacement copper lug kit delivered; waiting on Saturday plant shutdown window for 11kV isolation permit.", IsTechnicalNote = true, CreatedAt = now.AddDays(-5) });
        actions[0].Comments.Add(new ActionComment { OrganizationId = apex.Id, AuthorUserId = apexManager.Id, Body = "Shutdown permit approved for this weekend; please coordinate LOTO sign-off with shift lead.", IsTechnicalNote = false, CreatedAt = now.AddDays(-3) });
        actions[4].Comments.Add(new ActionComment { OrganizationId = apex.Id, AuthorUserId = apexMaint.Id, Body = "Attached completion measurements: maximum pallet height 1.95m (clearance 650mm below deflectors).", IsTechnicalNote = true, CreatedAt = now.AddDays(-2) });
        actions[13].Comments.Add(new ActionComment { OrganizationId = apex.Id, AuthorUserId = apexEngineer.Id, Body = "Reopened: back-side of conduit sleeve was unsealed during physical verification.", IsTechnicalNote = true, CreatedAt = now.AddDays(-6) });

        _db.CorrectiveActions.AddRange(actions);
        await _db.SaveChangesAsync(cancellationToken);

        // 9. Historical Audit Logs (spanning 5 months for realistic Audit Logs & Recent Activity)
        var auditEntries = new[]
        {
            new AuditLog { OrganizationId = apex.Id, FacilityId = facPune.Id, UserId = apexEngineer.Id, UserEmail = apexEngineer.Email, ActionType = "Inspection.Approved", EntityType = "Inspection", EntityId = inspections[0].Id.ToString(), MetadataJson = "{\"inspectionNumber\":\"INS-2026-0001\"}", OccurredAt = now.AddMonths(-5).AddDays(5) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facAhd.Id, UserId = apexEngineer2.Id, UserEmail = apexEngineer2.Email, ActionType = "Inspection.Approved", EntityType = "Inspection", EntityId = inspections[1].Id.ToString(), MetadataJson = "{\"inspectionNumber\":\"INS-2026-0002\"}", OccurredAt = now.AddMonths(-4).AddDays(4) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facPune.Id, UserId = apexEngineer.Id, UserEmail = apexEngineer.Email, ActionType = "RiskFinding.Reassessed", EntityType = "RiskFinding", EntityId = findings[2].Id.ToString(), PreviousValueJson = "{\"score\":8,\"level\":\"Moderate\"}", NewValueJson = "{\"score\":3,\"level\":\"Low\"}", MetadataJson = "{\"findingCode\":\"RSK-2026-0003\"}", OccurredAt = now.AddDays(-45) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facChennai.Id, UserId = apexEngineer.Id, UserEmail = apexEngineer.Email, ActionType = "CorrectiveAction.Completed", EntityType = "CorrectiveAction", EntityId = actions[6].Id.ToString(), MetadataJson = "{\"actionCode\":\"ACT-2026-0007\"}", OccurredAt = now.AddDays(-38) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facBlr.Id, UserId = apexEngineer2.Id, UserEmail = apexEngineer2.Email, ActionType = "CorrectiveAction.Completed", EntityType = "CorrectiveAction", EntityId = actions[7].Id.ToString(), MetadataJson = "{\"actionCode\":\"ACT-2026-0008\"}", OccurredAt = now.AddDays(-28) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facHyd.Id, UserId = apexEngineer.Id, UserEmail = apexEngineer.Email, ActionType = "RiskFinding.Created", EntityType = "RiskFinding", EntityId = findings[10].Id.ToString(), NewValueJson = "{\"score\":16,\"level\":\"High\"}", MetadataJson = "{\"findingCode\":\"RSK-2026-0011\"}", OccurredAt = now.AddDays(-20) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facChennai.Id, UserId = apexEngineer2.Id, UserEmail = apexEngineer2.Email, ActionType = "Inspection.Submitted", EntityType = "Inspection", EntityId = inspections[5].Id.ToString(), MetadataJson = "{\"inspectionNumber\":\"INS-2026-0006\"}", OccurredAt = now.AddDays(-6) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facBlr.Id, UserId = apexMaint.Id, UserEmail = apexMaint.Email, ActionType = "CorrectiveAction.SubmittedForVerification", EntityType = "CorrectiveAction", EntityId = actions[4].Id.ToString(), MetadataJson = "{\"actionCode\":\"ACT-2026-0005\"}", OccurredAt = now.AddDays(-2) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facPune.Id, UserId = null, UserEmail = "system@riskops.internal", ActionType = "CorrectiveAction.OverdueEscalated", EntityType = "CorrectiveAction", EntityId = actions[0].Id.ToString(), NewValueJson = "{\"escalationLevel\":3}", MetadataJson = "{\"actionCode\":\"ACT-2026-0001\"}", OccurredAt = now.AddDays(-1) },
            new AuditLog { OrganizationId = apex.Id, FacilityId = facAhd.Id, UserId = null, UserEmail = "system@riskops.internal", ActionType = "CorrectiveAction.OverdueEscalated", EntityType = "CorrectiveAction", EntityId = actions[1].Id.ToString(), NewValueJson = "{\"escalationLevel\":3}", MetadataJson = "{\"actionCode\":\"ACT-2026-0002\"}", OccurredAt = now.AddDays(-1) },
            new AuditLog { OrganizationId = meridian.Id, FacilityId = merBhi.Id, UserId = meridianAdmin.Id, UserEmail = meridianAdmin.Email, ActionType = "RiskFinding.Created", EntityType = "RiskFinding", EntityId = findings[16].Id.ToString(), MetadataJson = "{\"findingCode\":\"RSK-2026-0001\"}", OccurredAt = now.AddDays(-40) }
        };

        _db.AuditLogs.AddRange(auditEntries);

        // 10. Default Escalation Policies, Custom Inspection Templates & Sample Notifications
        _db.EscalationPolicies.AddRange(
            new EscalationPolicy
            {
                OrganizationId = apex.Id,
                Tier1MaxDays = 7,
                Tier2MaxDays = 14,
                ReminderLeadDays = 3,
                Notes = "Standard industrial CAPA SLA escalation ladder (7d / 14d)."
            },
            new EscalationPolicy
            {
                OrganizationId = meridian.Id,
                Tier1MaxDays = 5,
                Tier2MaxDays = 10,
                ReminderLeadDays = 2,
                Notes = "Accelerated logistics terminal escalation ladder."
            });

        var sprinklerTemplate = new InspectionTemplate
        {
            OrganizationId = apex.Id,
            Name = "Fire Protection & Pump Room Deep Check",
            InspectionType = InspectionType.Scheduled,
            Description = "Comprehensive NFPA-inspired sprinkler riser, fire pump, and valve supervision checklist (portfolio template).",
            IsActive = true,
            Items =
            [
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.FireProtection, Prompt = "Confirm main riser pressure gauge matches baseline hydraulic demand and check for leaks.", SortOrder = 1 },
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.FireProtection, Prompt = "Verify all control valves are locked open and electronic tamper switches report normal.", SortOrder = 2 },
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.WaterDamage, Prompt = "Inspect suction tank level indicator, anti-vortex plate notes, and low-level alarm test.", SortOrder = 3 },
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.EmergencyPreparedness, Prompt = "Review diesel fire pump fuel reserve, starting battery voltage, and weekly churn log.", SortOrder = 4 }
            ]
        };

        var electricalTemplate = new InspectionTemplate
        {
            OrganizationId = apex.Id,
            Name = "Electrical Switchgear & Thermography Readiness",
            InspectionType = InspectionType.AdHoc,
            Description = "Targeted switchgear clearance, breaker labeling, and arc-flash readiness checklist.",
            IsActive = true,
            Items =
            [
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.ElectricalHazard, Prompt = "Verify 1-meter arc-flash clearance around all medium- and low-voltage panels.", SortOrder = 1 },
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.ElectricalHazard, Prompt = "Confirm latest infrared thermography survey has no unresolved hot-spot anomalies.", SortOrder = 2 },
                new InspectionTemplateItem { OrganizationId = apex.Id, Category = RiskCategory.HumanElement, Prompt = "Verify LOTO kits and updated single-line diagrams are accessible inside the electrical room.", SortOrder = 3 }
            ]
        };

        _db.InspectionTemplates.AddRange(sprinklerTemplate, electricalTemplate);

        _db.Notifications.AddRange(
            new Notification
            {
                OrganizationId = apex.Id,
                RecipientUserId = apexAdmin.Id,
                Type = NotificationType.ActionEscalated,
                Severity = NotificationSeverity.Critical,
                Title = "Escalation Tier 3: ACT-2026-0001",
                Message = "Overdue critical remediation action at Pune facility has crossed the Tier 3 threshold.",
                LinkUrl = $"/actions/{actions[0].Id}",
                IsRead = false,
                CreatedAt = now.AddDays(-1)
            },
            new Notification
            {
                OrganizationId = apex.Id,
                RecipientUserId = apexAdmin.Id,
                Type = NotificationType.InspectionSubmitted,
                Severity = NotificationSeverity.Info,
                Title = "Inspection Awaiting Review: INS-2026-0006",
                Message = "Chennai facility inspection was submitted and is ready for engineering review.",
                LinkUrl = $"/inspections/{inspections[5].Id}",
                IsRead = false,
                CreatedAt = now.AddDays(-2)
            },
            new Notification
            {
                OrganizationId = apex.Id,
                RecipientUserId = apexMaint.Id,
                Type = NotificationType.ActionAssigned,
                Severity = NotificationSeverity.Warning,
                Title = "Action Assigned: ACT-2026-0001",
                Message = "You have an overdue high-priority corrective action requiring evidence upload.",
                LinkUrl = $"/actions/{actions[0].Id}",
                IsRead = false,
                CreatedAt = now.AddDays(-3)
            },
            new Notification
            {
                OrganizationId = apex.Id,
                RecipientUserId = apexEngineer.Id,
                Type = NotificationType.ActionSubmitted,
                Severity = NotificationSeverity.Info,
                Title = "Pending Verification: ACT-2026-0005",
                Message = "Bengaluru remediation evidence was submitted and awaits Risk Engineer verification.",
                LinkUrl = $"/actions/{actions[4].Id}",
                IsRead = false,
                CreatedAt = now.AddDays(-2)
            },
            new Notification
            {
                OrganizationId = apex.Id,
                RecipientUserId = apexExec.Id,
                Type = NotificationType.Announcement,
                Severity = NotificationSeverity.Info,
                Title = "Quarterly Executive Risk Pack Ready",
                Message = "Portfolio risk rankings, historical window comparisons, and asset maintenance reports are now live.",
                LinkUrl = "/analytics",
                IsRead = false,
                CreatedAt = now.AddDays(-1)
            });

        // 11. Sample Fire-Protection Impairment (Red-Tag) Permits
        var dryRiserAsset = await _db.Assets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.OrganizationId == apex.Id && a.AssetTag == "AST-0007", cancellationToken);
        var pumpAsset = await _db.Assets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.OrganizationId == apex.Id && a.AssetTag == "AST-0002", cancellationToken);

        _db.ImpairmentPermits.AddRange(
            new ImpairmentPermit
            {
                OrganizationId = apex.Id,
                PermitCode = $"IMP-{now.Year}-0001",
                FacilityId = facChennai.Id,
                AssetId = dryRiserAsset?.Id,
                SystemAffected = "Dry-Pipe ESFR Sprinkler Riser #1 (Cold Vault North)",
                Reason = "Scheduled valve clapper gasket replacement and pressure-switch recalibration.",
                Status = ImpairmentStatus.Active,
                FireWatchAssigned = true,
                FireWatchOwner = "Priya Subramanian (Shift Team B)",
                Precautions = "Hot work suspended in Cold Vault North; portable CO2/ABC extinguishers staged at 15m intervals; continuous fire watch logging hourly.",
                ScheduledStartAt = now.AddHours(-6),
                ExpectedRestoreAt = now.AddHours(18),
                ActivatedAt = now.AddHours(-5),
                CreatedByUserId = apexManager2.Id
            },
            new ImpairmentPermit
            {
                OrganizationId = apex.Id,
                PermitCode = $"IMP-{now.Year}-0002",
                FacilityId = facPune.Id,
                AssetId = pumpAsset?.Id,
                SystemAffected = "Diesel Fire Pump Suction Valve",
                Reason = "Annual strainer flush and packing gland replacement.",
                Status = ImpairmentStatus.Restored,
                FireWatchAssigned = true,
                FireWatchOwner = "Karthik Reddy",
                Precautions = "Backup electric jockey pump held online; emergency response team notified.",
                ScheduledStartAt = now.AddDays(-12),
                ExpectedRestoreAt = now.AddDays(-12).AddHours(8),
                ActivatedAt = now.AddDays(-12),
                RestoredAt = now.AddDays(-12).AddHours(6),
                RestorationNotes = "Valve returned to locked-open position; churn test passed at rated pressure.",
                CreatedByUserId = apexEngineer.Id,
                RestoredByUserId = apexEngineer.Id
            });

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Demo seed complete: 2 organizations, 7 facilities, 30 assets, 9 inspections, 18 risk findings, 16 corrective actions, 2 inspection templates, 2 impairment permits.");
    }

    private async Task<ApplicationUser> CreateUserAsync(
        Guid orgId,
        string email,
        string fullName,
        string jobTitle,
        string password,
        IEnumerable<string> roles)
    {
        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null) return existing;

        var user = new ApplicationUser
        {
            OrganizationId = orgId,
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            JobTitle = jobTitle,
            IsActive = true,
            CreatedAt = DateTime.UtcNow.AddMonths(-6)
        };

        var result = await _userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Failed to seed user '{email}': {string.Join("; ", result.Errors.Select(e => e.Description))}");
        }

        await _userManager.AddToRolesAsync(user, roles);
        return user;
    }
}
