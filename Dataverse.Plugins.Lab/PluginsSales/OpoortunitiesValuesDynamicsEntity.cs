using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Dataverse.Plugins.Lab.PluginsSales
{
    /// <summary>
    /// Dispara quando uma Oportunidade é fechada como Ganha (mensagem Win).
    /// Recalcula o total de oportunidades abertas da Conta e registra auditoria no Trace.
    /// </summary>
    public class OpportunityWinAccountPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1 || context.MessageName != "Win" || context.PrimaryEntityName != "opportunity")
                return;

            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            // Em Win, OpportunityClose costuma vir em InputParameters["OpportunityClose"] (Entity)
            Entity opportunityClose = context.InputParameters.Contains("OpportunityClose")
                ? context.InputParameters["OpportunityClose"] as Entity
                : null;

            EntityReference opportunityRef = opportunityClose?.GetAttributeValue<EntityReference>("opportunityid");
            Guid opportunityId = opportunityRef?.Id ?? context.PrimaryEntityId;

            if (opportunityId == Guid.Empty)
            {
                tracingService.Trace("OpportunityWinPlugin: Não foi possível identificar o Id da oportunidade.");
                return;
            }

            tracingService.Trace($"OpportunityWinPlugin: Oportunidade {opportunityId} ganha.");

            Entity opp = service.Retrieve("opportunity", opportunityId, new ColumnSet("parentaccountid", "estimatedvalue"));
            EntityReference accountRef = opp.GetAttributeValue<EntityReference>("parentaccountid");

            if (accountRef != null && accountRef.Id != Guid.Empty)
            {
                OpportunitiesUpdateAccountTotalPlugin.AccountRevenueCalculator.Recalculate(service, tracingService, accountRef.Id);
            }

            // Exemplo de ação específica de negócio ao ganhar:
            // criar tarefa de follow-up pós-venda para o dono da oportunidade
            Entity followUpTask = new Entity("task")
            {
                ["subject"] = "Onboarding do cliente - Oportunidade ganha",
                ["description"] = "Gerado automaticamente pelo plugin OpportunityWinAccountPlugin.",
                ["regardingobjectid"] = new EntityReference("opportunity", opportunityId),
                ["scheduledend"] = DateTime.UtcNow.AddDays(3)
            };

            if (accountRef != null && accountRef.Id != Guid.Empty)
            {
                followUpTask["regardingobjectid"] = accountRef;
            }

            service.Create(followUpTask);
            tracingService.Trace("OpportunityWinPlugin: Tarefa de onboarding criada.");
        }
    }

    /// <summary>
    /// Dispara quando uma Oportunidade é fechada como Perdida (mensagem Lose).
    /// Recalcula a Conta e permite validar/registrar motivo da perda.
    /// </summary>
    public class OpportunityLoseAccountPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1 || context.MessageName != "Lose" || context.PrimaryEntityName != "opportunity")
                return;

            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            Entity opportunityClose = context.InputParameters.Contains("OpportunityClose")
                ? context.InputParameters["OpportunityClose"] as Entity
                : null;

            EntityReference opportunityRef = opportunityClose?.GetAttributeValue<EntityReference>("opportunityid");
            Guid opportunityId = opportunityRef?.Id ?? context.PrimaryEntityId;

            if (opportunityId == Guid.Empty)
                return;

            tracingService.Trace($"OpportunityLosePlugin: Oportunidade {opportunityId} perdida.");

            Entity opp = service.Retrieve("opportunity", opportunityId, new ColumnSet("parentaccountid"));
            EntityReference accountRef = opp.GetAttributeValue<EntityReference>("parentaccountid");

            if (accountRef != null && accountRef.Id != Guid.Empty)
            {
                OpportunitiesUpdateAccountTotalPlugin.AccountRevenueCalculator.Recalculate(service, tracingService, accountRef.Id);
            }
        }
    }

    /// <summary>
    /// Dispara na troca de proprietário (mensagem Assign).
    /// Exemplo em Oportunidade (ou qualquer entidade configurada no Step).
    /// </summary>
    public class OpportunityAssignAuditPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1 || context.MessageName != "Assign")
                return;

            if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is EntityReference targetRef))
                return;

            if (!context.InputParameters.Contains("Assignee") || !(context.InputParameters["Assignee"] is EntityReference assigneeRef))
                return;

            var serviceFactory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            Entity preImage = context.PreEntityImages.Contains("PreImage")
                ? context.PreEntityImages["PreImage"] as Entity
                : null;

            EntityReference oldOwnerRef = preImage?.GetAttributeValue<EntityReference>("ownerid");

            tracingService.Trace(
                $"Assign em {targetRef.LogicalName} ({targetRef.Id}): " +
                $"de {(oldOwnerRef?.Id.ToString() ?? "desconhecido")} para {assigneeRef.Id} ({assigneeRef.LogicalName}).");

            // Exemplo de bloqueio por regra de negócio:
            // impede atribuir para uma fila/equipe se o registro for de um tipo específico
            if (assigneeRef.LogicalName == "team" && targetRef.LogicalName == "opportunity")
            {
                throw new InvalidPluginExecutionException(
                    "Oportunidades não podem ser atribuídas diretamente a uma equipe. Atribua a um usuário.");
            }
        }
    }

    /// <summary>
    /// Trata chamadas explícitas de SetState / SetStateDynamicEntity (quando usadas por integrações ou APIs).
    /// </summary>
    public class SetStateAuditPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            var tracingService = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            var context = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1)
                return;

            if (context.MessageName != "SetState" && context.MessageName != "SetStateDynamicEntity")
                return;

            EntityReference entityRef = context.InputParameters.Contains("EntityMoniker")
                ? context.InputParameters["EntityMoniker"] as EntityReference
                : null;

            OptionSetValue state = context.InputParameters.Contains("State")
                ? context.InputParameters["State"] as OptionSetValue
                : null;

            OptionSetValue status = context.InputParameters.Contains("Status")
                ? context.InputParameters["Status"] as OptionSetValue
                : null;

            tracingService.Trace(
                $"{context.MessageName} em {entityRef?.LogicalName} ({entityRef?.Id}) -> " +
                $"State={state?.Value}, Status={status?.Value}");
        }
    }
}