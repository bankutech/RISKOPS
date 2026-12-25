export type RoleName =
  | 'Administrator'
  | 'RiskEngineer'
  | 'FacilityManager'
  | 'MaintenanceEngineer'
  | 'Management';

export type FacilityType =
  | 'Manufacturing'
  | 'Warehouse'
  | 'ColdChain'
  | 'ChemicalStorage'
  | 'DataCenter'
  | 'Utilities'
  | 'OfficeCommercial'
  | 'LogisticsHub';

export type FacilityStatus = 'Active' | 'Commissioning' | 'UnderMaintenance' | 'Inactive';

export type AssetCategory =
  | 'ElectricalInfrastructure'
  | 'FireProtection'
  | 'IndustrialMachinery'
  | 'WaterInfrastructure'
  | 'StorageFacility'
  | 'EmergencySystem'
  | 'BuildingInfrastructure';

export type AssetStatus = 'Operational' | 'Degraded' | 'UnderMaintenance' | 'OutOfService' | 'Decommissioned';
export type AssetCriticality = 'Low' | 'Medium' | 'High' | 'MissionCritical';
export type MaintenanceOutcome = 'Passed' | 'RepairsRequired' | 'Partial' | 'Deferred';

export type InspectionType = 'Scheduled' | 'AdHoc' | 'FollowUp' | 'Impairment' | 'NaturalHazardReadiness';
export type InspectionStatus = 'Draft' | 'InProgress' | 'Submitted' | 'UnderReview' | 'Approved';
export type InspectionItemResponse = 'Pending' | 'Pass' | 'Fail' | 'ObservationNeeded' | 'NotApplicable';

export type RiskCategory =
  | 'FireProtection'
  | 'ElectricalHazard'
  | 'ProcessSafety'
  | 'NaturalHazard'
  | 'WaterDamage'
  | 'StructuralIntegrity'
  | 'StorageHazard'
  | 'EmergencyPreparedness'
  | 'HumanElement'
  | 'EquipmentBreakdown';

export type RiskLevel = 'Low' | 'Moderate' | 'High' | 'Critical';
export type RiskFindingStatus = 'Open' | 'InRemediation' | 'Mitigated' | 'Accepted' | 'Closed';
export type AssessmentType = 'Initial' | 'Reassessment' | 'PostMitigation';

export type ActionPriority = 'Low' | 'Medium' | 'High' | 'Critical';
export type CorrectiveActionStatus =
  | 'Open'
  | 'Assigned'
  | 'InProgress'
  | 'PendingVerification'
  | 'Completed'
  | 'Reopened'
  | 'Cancelled';

export type AttachmentEntityType = 'Facility' | 'Asset' | 'Inspection' | 'RiskFinding' | 'CorrectiveAction';

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
}

export interface AuthUser {
  id: string;
  organizationId: string;
  organizationName: string;
  isDemoOrganization: boolean;
  email: string;
  fullName: string;
  jobTitle?: string | null;
  roles: RoleName[];
  assignedFacilityIds: string[];
  twoFactorEnabled?: boolean;
}

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  user: AuthUser | null;
  requiresMfa?: boolean;
  mfaToken?: string | null;
}

export interface MfaSetupResponse {
  sharedKey: string;
  authenticatorUri: string;
}

export interface OrganizationDto {
  id: string;
  code: string;
  name: string;
  industry: string;
  headquartersLocation: string;
  contactEmail?: string | null;
  description?: string | null;
  isDemoData: boolean;
  isActive: boolean;
  createdAt: string;
}

export interface UserDto {
  id: string;
  organizationId: string;
  email: string;
  fullName: string;
  jobTitle?: string | null;
  isActive: boolean;
  roles: RoleName[];
  assignedFacilityIds: string[];
  createdAt: string;
}

export interface AssignableUserDto {
  id: string;
  fullName: string;
  jobTitle?: string | null;
  roles: RoleName[];
}

export interface RiskScoringConfigDto {
  id: string;
  version: number;
  lowMax: number;
  moderateMax: number;
  highMax: number;
  criticalMin: number;
  lowSlaDays: number;
  moderateSlaDays: number;
  highSlaDays: number;
  criticalSlaDays: number;
  isActive: boolean;
  notes?: string | null;
  createdByName?: string | null;
  createdAt: string;
}

export interface FacilityOptionDto {
  id: string;
  code: string;
  name: string;
  type: FacilityType;
  status: FacilityStatus;
}

export interface FacilityManagerSummaryDto {
  userId: string;
  fullName: string;
  email: string;
  assignedAt: string;
}

export interface FacilityDto {
  id: string;
  code: string;
  name: string;
  type: FacilityType;
  status: FacilityStatus;
  addressLine: string;
  city: string;
  stateProvince: string;
  country: string;
  postalCode: string;
  floorAreaSqMeters: number;
  yearBuilt?: number | null;
  occupantCount?: number | null;
  primaryOperations?: string | null;
  notes?: string | null;
  assetCount: number;
  openFindingsCount: number;
  criticalFindingsCount: number;
  overdueActionsCount: number;
  totalInspectionsCount: number;
  managers: FacilityManagerSummaryDto[];
  rowVersion: string;
  createdAt: string;
  updatedAt?: string | null;
}

export interface FacilityOverviewDto {
  facility: FacilityDto;
  assetsByCategory: CategoryCountDto[];
  findingsByLevel: RiskLevelCountDto[];
  recentActivity: AuditLogDto[];
}

export interface AssetDto {
  id: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  assetTag: string;
  name: string;
  category: AssetCategory;
  status: AssetStatus;
  criticality: AssetCriticality;
  manufacturer?: string | null;
  model?: string | null;
  serialNumber?: string | null;
  locationWithinFacility?: string | null;
  installedAt?: string | null;
  lastMaintenanceAt?: string | null;
  nextMaintenanceAt?: string | null;
  technicalNotes?: string | null;
  openFindingsCount: number;
  rowVersion: string;
  createdAt: string;
  updatedAt?: string | null;
}

export interface AssetMaintenanceRecordDto {
  id: string;
  assetId: string;
  performedByUserId: string;
  performedByName: string;
  performedAt: string;
  maintenanceType: string;
  summary: string;
  outcome: MaintenanceOutcome;
  nextDueAt?: string | null;
  workOrderReference?: string | null;
  createdAt: string;
}

export interface AssetDetailDto {
  asset: AssetDto;
  maintenanceHistory: AssetMaintenanceRecordDto[];
  inspectionHistory: InspectionSummaryDto[];
  riskFindings: RiskFindingSummaryDto[];
}

export interface InspectionSummaryDto {
  id: string;
  inspectionNumber: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  title: string;
  type: InspectionType;
  status: InspectionStatus;
  leadInspectorId: string;
  leadInspectorName: string;
  reviewedById?: string | null;
  reviewedByName?: string | null;
  scheduledDate: string;
  startedAt?: string | null;
  submittedAt?: string | null;
  approvedAt?: string | null;
  assetCount: number;
  itemCount: number;
  failedItemCount: number;
  findingsCount: number;
  recurrenceIntervalDays?: number | null;
  nextScheduledDate?: string | null;
}

export interface InspectionItemDto {
  id: string;
  inspectionId: string;
  assetId?: string | null;
  assetTag?: string | null;
  assetName?: string | null;
  category: RiskCategory;
  prompt: string;
  response: InspectionItemResponse;
  observationNotes?: string | null;
  sortOrder: number;
}

export interface InspectionDetailDto {
  id: string;
  inspectionNumber: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  title: string;
  type: InspectionType;
  status: InspectionStatus;
  leadInspectorId: string;
  leadInspectorName: string;
  reviewedById?: string | null;
  reviewedByName?: string | null;
  scheduledDate: string;
  startedAt?: string | null;
  submittedAt?: string | null;
  reviewedAt?: string | null;
  approvedAt?: string | null;
  scopeSummary?: string | null;
  summaryNotes?: string | null;
  reviewNotes?: string | null;
  assets: { id: string; assetTag: string; name: string; category: AssetCategory }[];
  items: InspectionItemDto[];
  riskFindings: RiskFindingSummaryDto[];
  allowedNextStates: InspectionStatus[];
  rowVersion: string;
  createdAt: string;
  updatedAt?: string | null;
  templateId?: string | null;
  templateName?: string | null;
  recurrenceIntervalDays?: number | null;
  nextScheduledDate?: string | null;
  spawnedNextInspectionId?: string | null;
}

export interface RiskFindingSummaryDto {
  id: string;
  findingCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  assetId?: string | null;
  assetTag?: string | null;
  assetName?: string | null;
  inspectionId?: string | null;
  inspectionNumber?: string | null;
  title: string;
  category: RiskCategory;
  status: RiskFindingStatus;
  currentLikelihood: number;
  currentSeverity: number;
  currentScore: number;
  currentLevel: RiskLevel;
  openActionsCount: number;
  identifiedAt: string;
  lastAssessedAt?: string | null;
}

export interface RiskAssessmentDto {
  id: string;
  riskFindingId: string;
  scoringConfigVersion: number;
  type: AssessmentType;
  likelihood: number;
  severity: number;
  calculatedScore: number;
  riskLevel: RiskLevel;
  explanation: string;
  rationale: string;
  evidenceNotes?: string | null;
  assessedById: string;
  assessedByName: string;
  assessedAt: string;
}

export interface RiskFindingDetailDto {
  id: string;
  findingCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  assetId?: string | null;
  assetTag?: string | null;
  assetName?: string | null;
  inspectionId?: string | null;
  inspectionNumber?: string | null;
  inspectionItemId?: string | null;
  title: string;
  description: string;
  category: RiskCategory;
  status: RiskFindingStatus;
  currentLikelihood: number;
  currentSeverity: number;
  currentScore: number;
  currentLevel: RiskLevel;
  currentExplanation: string;
  scoringConfigVersion: number;
  recommendedAction: string;
  identifiedAt: string;
  identifiedById: string;
  identifiedByName: string;
  lastAssessedAt?: string | null;
  assessmentHistory: RiskAssessmentDto[];
  correctiveActions: CorrectiveActionSummaryDto[];
  scoreDisclaimer: string;
  rowVersion: string;
  createdAt: string;
  updatedAt?: string | null;
}

export interface CorrectiveActionSummaryDto {
  id: string;
  actionCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  riskFindingId: string;
  riskFindingCode: string;
  riskFindingTitle: string;
  riskLevel: RiskLevel;
  title: string;
  priority: ActionPriority;
  status: CorrectiveActionStatus;
  assignedToUserId?: string | null;
  assignedToName?: string | null;
  dueDate: string;
  progressPercent: number;
  isOverdue: boolean;
  escalationLevel: number;
  completedAt?: string | null;
  createdAt: string;
  dependsOnActionId?: string | null;
  dependsOnActionCode?: string | null;
  dependsOnActionStatus?: CorrectiveActionStatus | null;
}

export interface ActionCommentDto {
  id: string;
  correctiveActionId: string;
  authorUserId: string;
  authorName: string;
  body: string;
  isTechnicalNote: boolean;
  createdAt: string;
}

export interface ActionHistoryDto {
  id: string;
  correctiveActionId: string;
  fromStatus?: CorrectiveActionStatus | null;
  toStatus: CorrectiveActionStatus;
  changedByUserId: string;
  changedByName: string;
  comment?: string | null;
  changedAt: string;
}

export interface CorrectiveActionDetailDto {
  id: string;
  actionCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  riskFindingId: string;
  riskFindingCode: string;
  riskFindingTitle: string;
  riskScore: number;
  riskLevel: RiskLevel;
  title: string;
  description: string;
  priority: ActionPriority;
  status: CorrectiveActionStatus;
  assignedToUserId?: string | null;
  assignedToName?: string | null;
  createdByUserId: string;
  createdByName: string;
  verifiedByUserId?: string | null;
  verifiedByName?: string | null;
  dueDate: string;
  startedAt?: string | null;
  submittedForVerificationAt?: string | null;
  completedAt?: string | null;
  verifiedAt?: string | null;
  cancelledAt?: string | null;
  progressPercent: number;
  completionNotes?: string | null;
  verificationNotes?: string | null;
  rejectionReason?: string | null;
  cancellationReason?: string | null;
  isOverdue: boolean;
  escalationLevel: number;
  lastEscalatedAt?: string | null;
  comments: ActionCommentDto[];
  history: ActionHistoryDto[];
  allowedNextStates: CorrectiveActionStatus[];
  rowVersion: string;
  createdAt: string;
  updatedAt?: string | null;
  dependsOnActionId?: string | null;
  dependsOnActionCode?: string | null;
  dependsOnActionTitle?: string | null;
  dependsOnActionStatus?: CorrectiveActionStatus | null;
  isBlockedByDependency?: boolean;
}

export interface AttachmentDto {
  id: string;
  entityType: AttachmentEntityType;
  entityId: string;
  originalFileName: string;
  contentType: string;
  sizeBytes: number;
  sha256Hash: string;
  storageProvider: string;
  uploadedByUserId: string;
  uploadedByName: string;
  uploadedAt: string;
}

export interface AuditLogDto {
  id: string;
  organizationId?: string | null;
  facilityId?: string | null;
  facilityName?: string | null;
  userId?: string | null;
  userEmail?: string | null;
  actionType: string;
  entityType: string;
  entityId: string;
  previousValueJson?: string | null;
  newValueJson?: string | null;
  metadataJson?: string | null;
  correlationId?: string | null;
  ipAddress?: string | null;
  occurredAt: string;
}

export interface CategoryCountDto {
  category: string;
  count: number;
}

export interface RiskLevelCountDto {
  level: RiskLevel;
  count: number;
}

export interface MatrixCellDto {
  likelihood: number;
  severity: number;
  score: number;
  level: RiskLevel;
  count: number;
}

export interface FacilityComparisonDto {
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  type: FacilityType;
  assetCount: number;
  openFindings: number;
  criticalFindings: number;
  highFindings: number;
  moderateFindings: number;
  lowFindings: number;
  overdueActions: number;
  completedActions: number;
  averageRiskScore: number;
  inspectionsCount: number;
}

export interface MonthlyTrendPointDto {
  month: string;
  findingsIdentified: number;
  highOrCriticalIdentified: number;
  actionsCompleted: number;
  inspectionsApproved: number;
  averageAssessmentScore: number;
}

export interface DashboardDto {
  totalFacilities: number;
  totalAssets: number;
  totalInspections: number;
  pendingReviewInspections: number;
  totalOpenFindings: number;
  criticalFindings: number;
  highFindings: number;
  overdueActions: number;
  completedActions: number;
  averageRiskScore: number;
  riskDistribution: RiskLevelCountDto[];
  riskMatrix: MatrixCellDto[];
  facilityComparison: FacilityComparisonDto[];
  categoryBreakdown: CategoryCountDto[];
  monthlyTrends: MonthlyTrendPointDto[];
  recentActivities: AuditLogDto[];
  urgentOverdueActions: CorrectiveActionSummaryDto[];
  activeScoringConfig: RiskScoringConfigDto;
  isDemoData: boolean;
  activeImpairmentsCount?: number;
}

export interface ReportMetadataDto {
  reportKey: string;
  title: string;
  description: string;
  format: string;
  requiresFacilitySelection: boolean;
}

export type NotificationType =
  | 'InspectionAssigned'
  | 'InspectionSubmitted'
  | 'InspectionReviewed'
  | 'ActionAssigned'
  | 'ActionSubmitted'
  | 'ActionVerified'
  | 'ActionReopened'
  | 'ActionEscalated'
  | 'Announcement'
  | 'ImpairmentAlert';

export type NotificationSeverity = 'Info' | 'Warning' | 'Critical';

export interface NotificationDto {
  id: string;
  type: NotificationType;
  severity: NotificationSeverity;
  title: string;
  message: string;
  linkUrl?: string | null;
  isRead: boolean;
  readAt?: string | null;
  createdAt: string;
}

export interface NotificationListResponse {
  items: NotificationDto[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
  unreadCount: number;
}

export interface UnreadCountResponse {
  unreadCount: number;
}

export interface NotificationPreferenceDto {
  inspectionAssignmentsEnabled: boolean;
  actionAssignmentsEnabled: boolean;
  escalationAlertsEnabled: boolean;
  announcementsEnabled: boolean;
  updatedAt?: string | null;
}

export interface InspectionTemplateItemDto {
  id: string;
  category: RiskCategory;
  prompt: string;
  sortOrder: number;
}

export interface InspectionTemplateDto {
  id: string;
  name: string;
  inspectionType: InspectionType;
  description?: string | null;
  isActive: boolean;
  usageCount: number;
  items: InspectionTemplateItemDto[];
  createdAt: string;
  updatedAt?: string | null;
}

export interface EscalationPolicyDto {
  tier1MaxDays: number;
  tier2MaxDays: number;
  reminderLeadDays: number;
  notes?: string | null;
  updatedAt?: string | null;
}

export interface FacilityRiskRankingDto {
  rank: number;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  type: FacilityType;
  weightedRiskIndex: number;
  openFindings: number;
  criticalFindings: number;
  highFindings: number;
  overdueActions: number;
  averageRiskScore: number;
}

export interface ReassessmentRecommendationDto {
  riskFindingId: string;
  findingCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  title: string;
  currentLevel: RiskLevel;
  currentScore: number;
  lastAssessedAt?: string | null;
  daysSinceAssessment: number;
  reason: string;
}

export interface RiskIntelligenceDto {
  inspectionCompletionRatePct: number;
  capaOnTimeClosureRatePct: number;
  averageScoreReductionPct: number;
  reassessedFindingsCount: number;
  overdueMaintenanceAssetsCount: number;
  upcomingScheduledInspectionsCount: number;
  escalationPolicy: EscalationPolicyDto;
  facilityRankings: FacilityRiskRankingDto[];
  reassessmentRecommendations: ReassessmentRecommendationDto[];
  indexDisclaimer: string;
}

export interface ScoringBandShiftDto {
  fromLevel: RiskLevel;
  toLevel: RiskLevel;
  count: number;
}

export interface ScoringImpactPreviewDto {
  currentConfigVersion: number;
  totalOpenFindingsEvaluated: number;
  unchangedCount: number;
  escalatedCount: number;
  downgradedCount: number;
  shifts: ScoringBandShiftDto[];
}

export type ImpairmentStatus = 'Scheduled' | 'Active' | 'Restored' | 'Cancelled';

export interface ImpairmentPermitDto {
  id: string;
  permitCode: string;
  facilityId: string;
  facilityCode: string;
  facilityName: string;
  assetId?: string | null;
  assetTag?: string | null;
  assetName?: string | null;
  systemAffected: string;
  reason: string;
  status: ImpairmentStatus;
  fireWatchAssigned: boolean;
  fireWatchOwner?: string | null;
  precautions: string;
  scheduledStartAt: string;
  expectedRestoreAt: string;
  activatedAt?: string | null;
  restoredAt?: string | null;
  restorationNotes?: string | null;
  cancelledAt?: string | null;
  cancellationReason?: string | null;
  createdByUserId: string;
  createdByName: string;
  restoredByUserId?: string | null;
  restoredByName?: string | null;
  isOverdue: boolean;
  allowedNextStates: ImpairmentStatus[];
  rowVersion: string;
  createdAt: string;
}
