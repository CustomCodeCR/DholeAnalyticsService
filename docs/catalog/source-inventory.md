# Phase 01 — Source inventory (initial inspected baseline)

This is a design inventory, not proof of ingestion, published datasets, or source authorization. Every source is unavailable until its versioned event/backfill contract, row policy, reconciliation and freshness are proven. Do not query transactional databases directly.

| Owner | Develop version inspected | Contract / implementation inspected | Grain and initial access constraints |
|---|---|---|---|
| DholePricingService | 1.35.17 | src/Dhole.Pricing.Contracts/Rates/Response/RateDto.cs; RateRevisionDto.cs; RateDetailDto.cs | One quote option per RateDto.Id, separate revision and cost line grain. GroupQuoteNumber/CommercialGroupId and AcceptedAtUtc need canonical sale continuity rules. pricing.rate.view plus source record policy; costs require separate approval and pricing.cost.view where applicable. |
| DholeOperationsService | 0.44.4 | src/Dhole.Operations.Domain/Models/OperationsCase.cs; OperationsAcceptedQuote.cs; src/Dhole.Operations.Contracts/Events/OperationsEvent.cs | One case per Id, CompanyId and Idtra; separate stage/assignment facts. SourceQuoteId/SourceQuoteOptionId may link several cases to one quote. operations.case.read/read-all, company/team/user and department restrictions. Event envelope has Id, EventName, JsonPayload, OccurredAtUtc; versioned event/payload contract still needed. |
| DholeCRMService | 1.47.0 | src/Dhole.Crm.Api/Endpoints/AccountEndpoints.cs; LeadEndpoints.cs; CommercialOpportunityEndpoints.cs | One account/lead/opportunity, not one contact. Source read/read-all scopes and effective ownership/access rules. Exclude contacts, credit and personal details from initial dataset. |
| DholeConfigService | 1.13.1 | src/Dhole.Config.Domain/Catalogs/Entities/CatalogItem.cs; CatalogGroup.cs | One catalog item by Id and CatalogGroupId. Code/Slug/Name labels, current and historical labels distinguished; metadata JSON excluded by default. config.catalog-items.view; source group restrictions still required. |
| SRM owner: DholeConfigService | 1.13.1 | src/Dhole.Config.Api/Endpoints/SrmCatalogEndpoints.cs | Existing /api/config/srm facade uses the same Config catalog tables: srm-suppliers, srm-evaluations, srm-contracts. Fixed scopes srm.supplier.read, srm.performance.read and srm.contract.read respectively. Bank/contact/fiscal data not part of initial inventory. No duplicate SRM service. |

## Confirmed candidate fields and grain

- Pricing: Id, RateCode, RevisionNumber, GroupQuoteNumber, CommercialGroupId, ClientAccountId, ClientLeadId, AcceptedAtUtc, CreatedAtUtc, Status, RateType, ShipmentMode, OperationType, TotalSaleUsd/TotalCostUsd/TotalUtilityUsd, TotalSaleCrc/TotalCostCrc/TotalUtilityCrc, ExchangeRateApplied, ExchangeRateDate. RateDetailDto.CommercialSaleSubtotal and CommercialUtilitySubtotal are distinct from persisted unit amounts; use origin-provided commercial snapshots. Original acceptance date and accepted alternative must be reconciled with the official sales ledger before publication.
- Operations: Id, CompanyId, Idtra, AccountId, ExecutiveUserId, SourceQuoteId, SourceQuoteOptionId, ModalityCode, OriginCountryCode, DestinationCountryCode, Status, CreatedAtUtc, UpdatedAtUtc, Version. Case stages: CaseId, DepartmentCode, TeamId, Status, StartedAtUtc, CompletedAtUtc. Assignments: CaseStageId, TeamId, UserId, AssignedAtUtc, ReleasedAtUtc. Sensitive opening JSON excluded.
- Config/SRM: Id, CatalogGroupId, Code, Slug, Name, IsActive, IsSystem; no raw MetadataJson until field classification is complete.

## Pending publication requirements
- F01.01: full producer/consumer event and permission inventory, CRM field mapping, approved source contract versions and completeness.
- F01.02–F01.05: domain definition types and validation initiated; durable persistence, semantic keys, revision administration, source owner approval and official formula validation remain.
- F01.06–F01.08: no catalog endpoint, data access, publication or backfill enabled by this commit; metadata policy is preparatory and fails closed. Effective source row permissions must be applied at every query/export/alert/realtime operation, never inferred from a module scope.
