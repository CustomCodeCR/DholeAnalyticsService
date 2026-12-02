using System.Security.Claims;
using Dhole.Analytics.Application.Formulas;

namespace Dhole.Analytics.Application.Studio;

public sealed record StudioField(string Key, string Label, string LabelEn, string Type, string? Unit = null, string? Scope = null, string? SourcePath = null);
public sealed record StudioDataset(string Key, string Label, string LabelEn, string Path, string Shape, string Identity,
    string DateField, string[] Scopes, StudioField[] Fields, string? Currency = null, string? CurrencyField = null, bool AcceptedOnly = false, string? BaseDataset = null, StudioRelationship[]? Relationships = null, string? FixedQuery = null, string? DateQuery = null);
public sealed record StudioRelationship(string Dataset, string ForeignKey, string Prefix, string[] Fields);
public sealed record StudioMeasure(string Label, string Expression, string? Window = null, int? WindowSize = null);
public sealed record StudioFilter(string Field, string Value, string? Op = null);
public sealed record StudioQuery(string Dataset, string[] Dimensions, StudioMeasure[] Measures, StudioFilter[]? Filters = null,
    int Limit = 100, string? Sort = null, string? From = null, string? To = null, string[]? Relations = null, string? JoinMode = null);
public static class StudioCatalog
{
    private static StudioField T(string key, string es, string en, string? scope = null) => new(key, es, en, "text", Scope: scope);
    private static StudioField N(string key, string es, string en, string? unit = null, string? scope = null) => new(key, es, en, "number", unit, scope);
    private static StudioField D(string key, string es, string en) => new(key, es, en, "date");
    private static StudioField B(string key, string es, string en) => new(key, es, en, "boolean");
    private static StudioField[] Dates(string date) => [D(date,"Fecha base","Base date"), T("month","Mes","Month"), T("day","Día","Day"), T("year","Año","Year"), T("quarter","Trimestre","Quarter"), T("week","Semana","Week")];
    private static readonly StudioField[] Quotes = [
        T("id","Identificador de cotización","Quote identifier"), T("rateCode","Código de tarifa","Rate code"), T("quoNumber","QUO","Quote"), T("idtraNumber","IDTRA","Case reference"),
        T("clientName","Cliente","Client"), T("executiveName","Vendedor","Seller"), T("shipmentMode","Modalidad","Mode"),
        T("polName","Origen","Origin"),T("poeName","Puerto de entrada","Port of entry"),T("podName","Destino","Destination"),
        T("containerTypeName","Equipo","Equipment"),N("containerQuantity","Cantidad de equipos","Equipment quantity"),
        T("status","Estado","Status"),T("currencyValue","Moneda","Currency"),
        D("createdAtUtc","Creación","Created"), D("acceptedAtUtc","Aceptación","Accepted"),D("validTo","Vencimiento","Expiration"),D("validFrom","Inicio vigencia","Valid from"),D("closedAtUtc","Cierre","Closed"),T("closedReason","Motivo cierre","Closure reason")];
    private static readonly string[] PricingScopes = ["pricing.rate-request.view-all"];
    private static StudioDataset Sales(string currency) => new("pricing.sales."+currency.ToLowerInvariant(),"Ventas aceptadas "+currency,"Accepted sales "+currency,
        "/api/pricing/rates/commercial-report","array","id","acceptedAtUtc",PricingScopes,
        [..Quotes, T("month","Mes","Month"),T("day","Día","Day"),T("year","Año","Year"),T("quarter","Trimestre","Quarter"),T("week","Semana","Week"),
        N("totalSaleAmount","Venta","Sale",currency),N("totalCostAmount","Costo","Cost",currency,"pricing.cost.view"),
        N("totalUtilityAmount","Utilidad","Profit",currency,"pricing.cost.view")],currency,"currencyValue",true,DateQuery:"commercial-approved");
    private static StudioDataset Opportunities(string? currency = null) => new(currency is null?"crm.opportunities":"crm.opportunities."+currency.ToLowerInvariant(),
        currency is null?"Oportunidades":"Oportunidades "+currency,currency is null?"Opportunities":"Opportunities "+currency,
        "/api/crm/opportunities","paged","id","createdAt",["crm.opportunity.read","crm.opportunity.read-all"],
        [T("id","Identificador","Identifier"),T("accountId","Cuenta ID","Account ID"),T("title","Oportunidad","Opportunity"),T("status","Estado","Status"),T("currencyCode","Moneda","Currency"),
         N("probabilityPct","Probabilidad","Probability"),..Dates("createdAt"),D("actualCloseAt","Cierre","Closed"),
         ..(currency is null?Array.Empty<StudioField>():new[]{N("amountEstimated","Monto estimado","Estimated amount",currency)})],currency,"currencyCode");
    private static StudioDataset Srm(string resource,string es,string en,string scope) => new("srm."+resource,es,en,"/api/config/srm/"+resource,"array","id","createdAt",[scope],
        [T("id","Identificador","Identifier"),T("name","Nombre","Name"),T("code","Código","Code"),B("isActive","Activo","Active"),..Dates("createdAt"),D("updatedAt","Actualización","Updated")]);
    private static StudioDataset Credit(string currency) => new("crm.credit."+currency.ToLowerInvariant(),
        "Límites de crédito aprobados "+currency,"Approved credit limits "+currency,
        "/api/crm/analytics/credit-profiles","paged","id","effectiveFrom",["crm.credit.read"],
        [T("id","Identificador","Identifier"),T("accountId","Cuenta ID","Account ID"),T("currencyCode","Moneda","Currency"),
         N("creditLimit","Límite de crédito (no saldo)","Credit limit (not balance)",currency),
         N("creditDays","Plazo","Credit days","d"),N("monthlyFinancingPct","Financiamiento mensual","Monthly financing","%"),
         N("lateInterestMonthlyPct","Interés moratorio mensual","Monthly late interest","%"),T("status","Estado","Status"),
         B("creditEnabled","Crédito habilitado","Credit enabled"),..Dates("effectiveFrom"),D("reviewAt","Revisión","Review"),
         D("approvedAt","Aprobación","Approved"),D("createdAt","Creación","Created"),D("updatedAt","Actualización","Updated")],
        currency,"currencyCode",FixedQuery:"currency="+currency);
    private static readonly StudioDataset[] Base = [
        new("pricing.quotes","Cotizaciones comerciales","Commercial quotations","/api/pricing/rates/commercial-report","array","id","createdAtUtc",PricingScopes,
            [..Quotes,T("month","Mes","Month"),T("day","Día","Day"),T("year","Año","Year"),T("quarter","Trimestre","Quarter"),T("week","Semana","Week")]),
        Sales("USD"),Sales("CRC"),Sales("EUR"),
        new("pricing.rateDetails","Cotizaciones y tarifas · detalle logístico","Quotes and rates · logistics detail","/api/pricing/rates","pagedNumber","id","createdAtUtc",["pricing.rate.view"],
            [T("id","Identificador","Identifier"),T("rateCode","Código","Code"),T("quoNumber","QUO","Quote"),T("idtraNumber","IDTRA","IDTRA"),
             T("clientAccountId","Cuenta CRM ID","CRM account ID"),T("clientLeadId","Prospecto ID","Lead ID"),T("clientName","Cliente","Client"),T("executiveName","Vendedor","Seller"),
             T("shipmentMode","Modalidad","Mode"),T("operationType","Tipo de operación","Operation type"),T("rateType","Tipo tarifa","Rate type"),T("status","Estado","Status"),
             T("agentId","Agente ID","Agent ID"),T("agentName","Agente","Agent"),T("carrierId","Naviera ID","Carrier ID"),T("carrierName","Naviera","Carrier"),
             T("polName","Origen","Origin"),T("poeName","Puerto entrada","Port of entry"),T("podName","Destino","Destination"),T("containerTypeName","Equipo","Equipment"),T("incotermName","Incoterm","Incoterm"),
             N("containerQuantity","Equipos","Equipment quantity"),N("totalPackages","Bultos","Packages"),N("totalPallets","Tarimas","Pallets"),
             N("totalWeightKg","Peso real","Weight","kg"),N("totalVolumeCbm","Volumen","Volume","m³"),N("kgPerCbm","Densidad","Density","kg/m³"),N("freeDays","Días libres","Free days","d"),
             N("transitDays","Tránsito","Transit","d"),N("storageDays","Almacenaje","Storage","d"),N("revisionNumber","Revisión","Revision"),
             B("requiredApproval","Requiere aprobación","Requires approval"),B("pendingReapproval","Reaprobación","Pending reapproval"),
             D("validFrom","Inicio vigencia","Valid from"),D("validTo","Fin vigencia","Valid to"),D("acceptedAtUtc","Aceptación","Accepted"),..Dates("createdAtUtc")],
             FixedQuery:"excludeTariffMasters=true&groupQuotes=false"),
        new("pricing.consolidations","Consolidados propios activos","Active own consolidations","/api/pricing/own-lcl-consolidations","array","id","etd",["pricing.own-lcl-consolidation.view"],
            [T("id","Identificador","Identifier"),N("consolidationNumber","Consecutivo","Consolidation number"),T("name","Consolidado","Consolidation"),T("booking","Booking","Booking"),T("carrierName","Naviera","Carrier"),
             T("containerName","Equipo","Equipment"),T("polName","Origen","Origin"),T("poeName","Entrada","Entry"),T("podName","Destino","Destination"),T("status","Estado","Status"),
             B("isActive","Activo","Active"),B("capacityReached","Capacidad alcanzada","Capacity reached"),N("maximumCbm","Capacidad","Capacity","m³"),N("approvedCbm","Volumen aprobado","Approved volume","m³"),N("remainingCbm","Volumen disponible","Remaining volume","m³"),..Dates("etd")]),
        new("pricing.requests","Solicitudes y SLA","Requests and SLA","/api/pricing/rate-requests/operational-report","requests","id","requestedAtUtc",PricingScopes,
            [T("id","Identificador","Identifier"),T("quoNumber","QUO","Quote"),T("status","Estado","Status"),T("priority","Prioridad","Priority"),
            B("isModification","Modificación","Modification"),T("sellerName","Vendedor","Seller"),T("clientName","Cliente","Client"),T("shipmentMode","Modalidad","Mode"),
            T("originName","Origen","Origin"),T("destinationName","Destino","Destination"),..Dates("requestedAtUtc"),
            D("dueAtUtc","Vence SLA","SLA due"),D("completedAtUtc","Completada","Completed"),N("response_hours","Horas de respuesta","Response hours","h"),B("within_sla","En SLA","Within SLA")]),
        new("pricing.pending","Seguimiento comercial","Sales follow-up","/api/pricing/rate-requests/operational-report","pendingSellerRates","rateId","createdAtUtc",PricingScopes,
            [T("rateId","Identificador","Identifier"),T("quoNumber","QUO","Quote"),T("clientName","Cliente","Client"),T("sellerName","Vendedor","Seller"),T("shipmentMode","Modalidad","Mode"),
             T("status","Estado","Status"),T("pendingStage","Etapa","Stage"),..Dates("createdAtUtc"),D("validToUtc","Vencimiento","Expiration")]),
        new("operations.cases","Trámites","Operations cases","/api/operations/cases","paged","id","createdAtUtc",["operations.case.read"],
            [T("id","Identificador","Identifier"),T("accountId","Cuenta ID","Account ID"),T("sourceQuoteId","Cotización ID","Quote ID"),T("sourceQuoteOptionId","Alternativa ID","Option ID"),T("executiveUserId","Ejecutivo ID","Executive ID"),T("assignedUserId","Operativo ID","Operator ID"),T("clientName","Cliente","Client"),T("assignedUserName","Operativo","Operator"),T("idtra","IDTRA","IDTRA"),T("quoteNumber","QUO","Quote"),T("modalityCode","Modalidad","Mode"),T("apertureType","Tipo de apertura","Opening type"),
             T("originCountryCode","País origen","Origin country"),T("destinationCountryCode","País destino","Destination country"),T("departmentCode","Departamento","Department"),
             T("departmentStatus","Estado departamento","Department status"),T("originStatusCode","Estado origen","Origin status"),T("teamName","Equipo","Team"),T("status","Estado","Status"),N("priority","Prioridad","Priority"),..Dates("createdAtUtc"),D("updatedAtUtc","Actualización","Updated")]),
        new("crm.accounts","Cuentas CRM","CRM accounts","/api/crm/accounts","paged","id","createdAt",["crm.account.read","crm.account.read-all"],
            [T("id","Identificador","Identifier"),T("displayName","Cuenta","Account"),T("customerTypeCode","Tipo cliente","Customer type"),T("categoryType","Tipo categoría","Category type"),
             T("categoryCode","Categoría","Category"),T("relationshipTypeCode","Relación","Relationship"),T("sourceCode","Fuente","Source"),..Dates("createdAt"),D("updatedAt","Actualización","Updated")]),
        new("crm.leads","Prospectos","Leads","/api/crm/leads","paged","id","createdAt",["crm.lead.read","crm.lead.read-all"],
            [T("id","Identificador","Identifier"),T("qualificationStatus","Calificación","Qualification"),T("sourceCode","Fuente","Source"),T("relationshipTypeCode","Relación","Relationship"),..Dates("createdAt"),D("updatedAt","Actualización","Updated")]),
        new("crm.activities","Actividades y visitas CRM","CRM activities and visits","/api/crm/activities","paged","id","createdAt",["crm.activity.read","crm.activity.read-all"],
            [T("id","Identificador","Identifier"),T("accountId","Cuenta ID","Account ID"),T("type","Tipo de actividad","Activity type"),T("status","Estado","Status"),
             T("outcome","Resultado","Outcome"),..Dates("createdAt"),D("scheduledStartAt","Inicio programado","Scheduled start"),D("scheduledEndAt","Fin programado","Scheduled end"),D("occurredAt","Realizada","Occurred"),N("activity_hours","Duración programada","Scheduled duration","h")]),
        Opportunities(),Opportunities("USD"),Opportunities("CRC"),Opportunities("EUR"),
        new("operations.stages","Historial de etapas operativas","Operations stage history","/api/operations/analytics/stages","paged","id","startedAtUtc",["operations.case.read"],
            [T("id","Etapa ID","Stage ID"),T("caseId","Trámite ID","Case ID"),T("idtra","IDTRA","IDTRA"),T("departmentCode","Departamento","Department"),
             T("status","Estado etapa","Stage status"),T("caseStatus","Estado trámite","Case status"),T("modalityCode","Modalidad","Mode"),T("apertureType","Tipo apertura","Opening type"),
             T("teamName","Equipo","Team"),T("originCountryCode","País origen","Origin country"),T("destinationCountryCode","País destino","Destination country"),
             ..Dates("startedAtUtc"),D("completedAtUtc","Finalización","Completion"),N("duration_hours","Duración de etapa","Stage duration","h") with {SourcePath="durationHours"}],
             DateQuery:"operations-stages"),
        new("operations.teams","Equipos operativos","Operations teams","/api/operations/teams","array","id","",["operations.team.read"],
            [T("id","Identificador","Identifier"),T("departmentCode","Departamento","Department"),T("name","Equipo","Team"),B("isActive","Activo","Active"),N("memberCount","Miembros","Members"),N("availableMembers","Disponibles","Available members"),N("supervisorCount","Supervisores","Supervisors"),N("capacityPoints","Capacidad","Capacity points")]),
        Srm("suppliers","Proveedores","Suppliers","srm.supplier.read"),
        Srm("evaluations","Evaluaciones","Evaluations","srm.performance.read"),
        Srm("contracts","Contratos","Contracts","srm.contract.read"),
        new("config.catalogItems","Catálogos y datos maestros","Catalogs and master data","/api/config/catalog-items","pagedNumber","id","createdAt",["config.catalog-items.view"],
            [T("id","Identificador","Identifier"),T("catalogGroupCode","Grupo","Group"),T("catalogGroupSlug","Categoría","Category"),T("code","Código","Code"),T("name","Nombre","Name"),T("value","Valor","Value"),B("isActive","Activo","Active"),B("isSystem","Sistema","System"),..Dates("createdAt"),D("updatedAt","Actualización","Updated")]),
        new("agent.definitions","Definiciones de agentes","Agent definitions","/api/agents/definitions","array","id","createdAtUtc",["agent.definitions.view"],
            [T("id","Identificador","Identifier"),T("providerId","Proveedor ID","Provider ID"),T("code","Código","Code"),T("name","Agente","Agent"),T("actionType","Acción","Action"),T("executionStrategy","Estrategia","Strategy"),B("isActive","Activo","Active"),..Dates("createdAtUtc"),D("updatedAtUtc","Actualización","Updated")]),
        new("agent.schedules","Programaciones de agentes","Agent schedules","/api/agents/schedules","array","id","",["agent.schedules.view"],
            [T("id","Identificador","Identifier"),T("name","Programación","Schedule"),T("agentDefinitionId","Agente ID","Agent ID"),T("providerId","Proveedor ID","Provider ID"),T("scheduleType","Tipo","Type"),T("timezone","Zona horaria","Timezone"),B("isActive","Activa","Active"),N("intervalMinutes","Intervalo","Interval","min"),N("maxRetries","Reintentos","Retries"),N("timeoutSeconds","Tiempo máximo","Timeout","s"),D("lastExecutionAt","Última ejecución","Last execution"),D("nextExecutionAt","Próxima ejecución","Next execution")]),
        new("content.campaigns","Campañas de marketing","Marketing campaigns","/api/content/campaigns","array","id","createdAtUtc",["cms.campaigns.view"],
            [T("id","Identificador","Identifier"),T("siteKey","Sitio","Site"),T("name","Campaña","Campaign"),T("status","Estado","Status"),T("goalType","Objetivo","Goal"),D("startsAtUtc","Inicio","Start"),D("endsAtUtc","Fin","End"),..Dates("createdAtUtc"),D("updatedAtUtc","Actualización","Updated")]),
        new("reports.templates","Plantillas de reportes","Report templates","/api/reports/templates","pagedNumber","id","createdAtUtc",["reports.templates.view"],
            [T("id","Identificador","Identifier"),T("code","Código","Code"),T("name","Plantilla","Template"),T("pageSize","Tamaño página","Page size"),T("orientation","Orientación","Orientation"),B("hasPreviewPdf","Tiene vista previa","Has preview"),B("isActive","Activa","Active"),..Dates("createdAtUtc"),D("updatedAtUtc","Actualización","Updated"),D("previewGeneratedAtUtc","Vista previa generada","Preview generated")]),
        Credit("USD"),Credit("CRC"),Credit("EUR"),
        new("crm.creditContracts","Contratos de crédito","Credit contracts","/api/crm/analytics/credit-contracts","paged","id","startDate",["crm.contract.read"],
            [T("id","Identificador","Identifier"),T("accountId","Cuenta ID","Account ID"),T("creditProfileId","Perfil ID","Credit profile ID"),
             T("status","Estado","Status"),B("autoRenew","Renovación automática","Auto renew"),..Dates("startDate"),
             D("renewalDate","Renovación","Renewal"),D("expiryDate","Vencimiento","Expiry"),D("createdAt","Creación","Created"),D("updatedAt","Actualización","Updated")]),
        new("auth.users","Usuarios y estado de acceso","Users and access status","/api/auth/users","pagedNumber","id","",["auth.users.view"],
            [T("id","Identificador","Identifier"),T("displayName","Usuario","User"),T("userTypeName","Tipo usuario","User type"),B("isActive","Activo","Active"),B("isLocked","Bloqueado","Locked"),D("lastLoginAt","Último acceso","Last login")]),
        new("auth.roles","Roles","Roles","/api/auth/roles","pagedNumber","id","",["auth.roles.view"],
            [T("id","Identificador","Identifier"),T("name","Rol","Role"),B("isSystemRole","Sistema","System"),B("isActive","Activo","Active")]),
        new("audit.events","Eventos de auditoría","Audit events","/api/auditlogs/events","pagedNumber","id","occurredAt",["auditlogs.events.view"],
            [T("id","Identificador","Identifier"),T("sourceService","Servicio","Service"),T("entityType","Entidad","Entity"),T("action","Acción","Action"),T("eventType","Tipo evento","Event type"),T("userName","Responsable","Actor"),B("hasError","Error","Error"),B("hasBeforeJson","Tiene antes","Has before"),B("hasAfterJson","Tiene después","Has after"),..Dates("occurredAt"),D("createdAt","Creación","Created")],DateQuery:"audit"),
        new("storage.files","Documentos y almacenamiento","Documents and storage","/api/storage/api/v1/storage/files","pagedNumber","id","createdAt",["storage.files.view"],
            [T("id","Identificador","Identifier"),T("providerName","Proveedor almacenamiento","Storage provider"),T("providerType","Tipo proveedor","Provider type"),T("contentType","Tipo documento","Content type"),T("extension","Extensión","Extension"),T("status","Estado","Status"),T("sourceService","Servicio","Service"),T("entityType","Entidad","Entity"),N("sizeInBytes","Tamaño","Size","bytes"),N("referenceCount","Referencias","References"),N("versionCount","Versiones","Versions"),..Dates("createdAt")]),
        new("notifications.inbox","Mis notificaciones","My notifications","/api/notifications/inbox","pagedNumber","recipientId","createdAtUtc",[],
            [T("recipientId","Identificador","Identifier"),T("notificationType","Tipo","Type"),T("entityType","Entidad","Entity"),..Dates("createdAtUtc"),D("readAtUtc","Lectura","Read"),B("is_read","Leída","Read"),N("read_hours","Tiempo hasta lectura","Time to read","h")]),
        new("extraction.emailJobs","Trabajos de extracción de correo","Email extraction jobs","/api/data-extraction/email/queue/jobs","pagedNumber","id","createdAtUtc",["ai.execution.view"],
            [T("id","Identificador","Identifier"),T("sourceType","Tipo fuente","Source type"),T("status","Estado","Status"),T("lastErrorCode","Código error","Error code"),N("attemptCount","Intentos","Attempts"),N("confidenceScore","Confianza","Confidence"),..Dates("createdAtUtc"),D("startedAt","Inicio","Started"),D("finishedAt","Fin","Finished"),N("processing_hours","Duración","Duration","h")]),
        new("ai.executions","Ejecuciones de IA","AI executions","/api/ai/executions","pagedNumber","id","startedAtUtc",["ai.execution.view"],
            [T("id","Identificador","Identifier"),T("profileKey","Perfil","Profile"),T("executionType","Tipo ejecución","Execution type"),T("status","Estado","Status"),T("providerType","Proveedor","Provider"),T("modelName","Modelo","Model"),T("errorCode","Código error","Error code"),
             N("durationMilliseconds","Duración","Duration","ms"),N("inputTokens","Tokens de entrada","Input tokens") with {SourcePath="tokenUsage.inputTokens"},N("outputTokens","Tokens de salida","Output tokens") with {SourcePath="tokenUsage.outputTokens"},N("totalTokens","Tokens totales","Total tokens") with {SourcePath="tokenUsage.totalTokens"},..Dates("startedAtUtc"),D("completedAtUtc","Fin","Completed")],DateQuery:"ai")
    ];
    private static StudioDataset Related(string key,string es,string en,string baseKey,params StudioRelationship[] relations)
    {
        var source=Base.Single(d=>d.Key==baseKey);
        var fields=source.Fields.Concat(relations.SelectMany(relation=>Base.Single(d=>d.Key==relation.Dataset).Fields
            .Where(f=>relation.Fields.Contains(f.Key,StringComparer.Ordinal))
            .Select(f=>f with {Key=relation.Prefix+"_"+f.Key,Label=relation.Prefix+" · "+f.Label,LabelEn=relation.Prefix+" · "+f.LabelEn}))).ToArray();
        return source with {Key=key,Label=es,LabelEn=en,Fields=fields,BaseDataset=baseKey,Relationships=relations};
    }
    private static StudioRelationship AccountRelation()=>new("crm.accounts","accountId","CRM",["displayName","customerTypeCode","categoryType","categoryCode","relationshipTypeCode","sourceCode"]);
    public static readonly StudioDataset[] All = [..Base,
        Related("pricing.rateDetails.accounts","Cotizaciones + clientes CRM","Quotes + CRM clients","pricing.rateDetails",new StudioRelationship("crm.accounts","clientAccountId","CRM",["displayName","categoryCode","customerTypeCode","relationshipTypeCode","sourceCode"])),
        ..new[]{"usd","crc","eur"}.Select(currency=>Related("pricing.sales."+currency+".logistics","Ventas aceptadas "+currency.ToUpperInvariant()+" + logística","Accepted sales "+currency.ToUpperInvariant()+" + logistics","pricing.sales."+currency,new StudioRelationship("pricing.rateDetails","id","Logistics",["clientAccountId","agentName","carrierName","incotermName","operationType","totalPackages","totalPallets","totalWeightKg","totalVolumeCbm","transitDays","freeDays"]))),
        Related("operations.cases.crm","Trámites + clientes CRM","Cases + CRM clients","operations.cases",AccountRelation()),
        Related("operations.cases.pricing","Trámites + cotizaciones","Cases + quotations","operations.cases",
            new StudioRelationship("pricing.quotes","sourceQuoteId","Pricing",["quoNumber","clientName","executiveName","shipmentMode","polName","poeName","podName","containerTypeName","status"])),
        Related("operations.cases.commercial","Trámites + CRM + Pricing","Cases + CRM + Pricing","operations.cases",AccountRelation(),
            new StudioRelationship("pricing.quotes","sourceQuoteId","Pricing",["quoNumber","clientName","executiveName","shipmentMode","polName","poeName","podName","containerTypeName","status"])),
        Related("crm.activities.accounts","Actividades + clientes","Activities + accounts","crm.activities",AccountRelation()),
        ..new[]{"usd","crc","eur"}.Select(currency=>Related("crm.opportunities."+currency+".accounts","Oportunidades "+currency.ToUpperInvariant()+" + clientes","Opportunities "+currency.ToUpperInvariant()+" + accounts","crm.opportunities."+currency,AccountRelation()))
    ];
    public static StudioDataset? Find(string? key) => All.FirstOrDefault(x=>x.Key==key);
    // Only relationships already defined by the source contracts may be selected.
    // The client supplies a prefix, never a table, key, URL or join predicate.
    public static StudioRelationship[] RelationOptions(StudioDataset source)
    {
        if(source.BaseDataset is not null)return [];
        return All.Where(d=>d.BaseDataset==source.Key).SelectMany(d=>d.Relationships??[])
            .GroupBy(r=>r.Prefix,StringComparer.Ordinal).Select(g=>g.First()).ToArray();
    }
    public static StudioDataset? Resolve(StudioQuery? query)
    {
        if(query is null||Find(query.Dataset) is not {} source)return null;
        var selected=query.Relations??[];
        if(selected.Length==0)return source;
        if(selected.Length>4||source.BaseDataset is not null||selected.Distinct(StringComparer.Ordinal).Count()!=selected.Length)return null;
        var options=RelationOptions(source);
        var relations=new List<StudioRelationship>();
        foreach(var key in selected)
        {
            var relation=options.FirstOrDefault(r=>r.Prefix==key);
            if(relation is null)return null;
            relations.Add(relation);
        }
        return Related(source.Key,source.Label,source.LabelEn,source.Key,relations.ToArray());
    }
    public static StudioField[] RelationFields(ClaimsPrincipal user,StudioDataset source,StudioRelationship relation)
    {
        if(!CanRead(user,source)||Find(relation.Dataset) is not {} target||!CanRead(user,target)||
           !Fields(user,source).Any(f=>f.Key==relation.ForeignKey)||!Fields(user,target).Any(f=>f.Key==target.Identity))return [];
        return Fields(user,target).Where(f=>relation.Fields.Contains(f.Key,StringComparer.Ordinal))
            .Select(f=>f with {Key=relation.Prefix+"_"+f.Key,Label=relation.Prefix+" · "+f.Label,LabelEn=relation.Prefix+" · "+f.LabelEn}).ToArray();
    }
    public static bool CanRead(ClaimsPrincipal user, StudioDataset d) =>
        AnalyticsAuthorization.HasScope(user,"analytics.datasource.query") &&
        (d.Key.StartsWith("crm.",StringComparison.Ordinal)?d.Scopes.Any(s=>AnalyticsAuthorization.HasScope(user,s)):d.Scopes.All(s=>AnalyticsAuthorization.HasScope(user,s))) &&
        (d.Relationships??[]).All(r=>Find(r.Dataset) is { } target&&CanRead(user,target));
    public static StudioField[] Fields(ClaimsPrincipal user, StudioDataset d) => CanRead(user,d)
        ? d.Fields.Where(f=>f.Scope is null||AnalyticsAuthorization.HasScope(user,f.Scope)).ToArray():[];
    public static FormulaType FormulaTypeFor(StudioField field) => field.Type switch
    {
        "number" => new(FormulaKind.Number,field.Unit),
        "date" => FormulaType.Instant,
        "boolean" => FormulaType.Boolean,
        _ => FormulaType.Text
    };
    public static bool ValidShape(StudioQuery? q)
    {
        if(q is null||Resolve(q) is not { } d||q.Dimensions is null||q.Measures is null||
            q.Dimensions.Length>6||q.Measures.Length is <1 or >12||q.Limit is <1 or >500||
            q.JoinMode is not (null or "inner" or "left")||q.JoinMode=="left"&&(d.Relationships?.Length??0)==0||
            q.Sort is not (null or "label" or "asc" or "desc")||!ValidDate(q.From)||!ValidDate(q.To)||
            q.From is not null&&q.To is not null&&string.CompareOrdinal(q.From,q.To)>0) return false;
        if(q.Dimensions.Distinct(StringComparer.Ordinal).Count()!=q.Dimensions.Length||
           q.Dimensions.Any(k=>!d.Fields.Any(f=>f.Key==k)))return false;
        if(q.Measures.Any(m=>m is null||string.IsNullOrWhiteSpace(m.Label)||m.Label.Length>120||
            string.IsNullOrWhiteSpace(m.Expression)||m.Expression.Length>4096||m.Window is not (null or "rank" or "denseRank" or "percentTotal" or "runningTotal" or "movingAverage" or "ytd" or "mtd" or "previous")||
            m.Window=="movingAverage" && m.WindowSize is not (>=2 and <=365)||m.Window!="movingAverage"&&m.WindowSize is not null))return false;
        if(q.Measures.Any(m=>m.Window is not null)&&q.Dimensions.Length==0)return false;
        if(q.Measures.Any(m=>m.Window is "movingAverage" or "ytd" or "mtd" or "previous" or "runningTotal")&&
            (q.Dimensions.Length!=1||q.Dimensions[0] is not ("day" or "week" or "month")))return false;
        if(q.Measures.Any(m=>m.Window is "ytd" or "mtd" && (!IsAdditive(m.Expression)||q.Dimensions[0]=="week"||m.Window=="mtd"&&q.Dimensions[0]!="day")))return false;
        if(q.Measures.Any(m=>m.Window is "runningTotal" or "percentTotal" && !IsAdditive(m.Expression)))return false;
        return q.Filters is null||q.Filters.Length<=10&&q.Filters.All(f=>f is not null&&
            d.Fields.FirstOrDefault(x=>x.Key==f.Field) is { } field&&StudioFilterRules.Valid(f,field));
    }
    private static bool IsAdditive(string expression)=>System.Text.RegularExpressions.Regex.IsMatch(expression,@"^(SUM\([A-Za-z_][A-Za-z_0-9]*\)|COUNT\(\)|COUNT\([A-Za-z_][A-Za-z_0-9]*\))$",System.Text.RegularExpressions.RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    private static bool ValidDate(string? value)=>value is null||DateOnly.TryParseExact(value,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _);
}
