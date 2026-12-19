using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static Dataverse.Plugins.Lab.PluginsSales.OpportunitiesDeleteAccountTotalPlugin;

namespace Dataverse.Plugins.Lab.PluginsSales
{
    public class OpportunitiesUpdateAccountTotalPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1)
            {
                tracingService.Trace($"OpportunityUpdateAccountTotalPlugin: Ignorado devido ao Depth = {context.Depth}.");
                return;
            }

            if (context.MessageName != "Update" || context.PrimaryEntityName != "opportunity")
                return;

            if (!context.InputParameters.Contains("Target") || !(context.InputParameters["Target"] is Entity targetOpportunity))
                return;

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            tracingService.Trace("OpportunityUpdateAccountTotalPlugin: Iniciando execução no Update.");

            HashSet<Guid> accountsToRecalculate = new HashSet<Guid>();

            Entity preImage = context.PreEntityImages.Contains("PreImage")
                ? context.PreEntityImages["PreImage"] as Entity
                : null;

            // 1. Conta anterior (caso estivesse vinculada antes do Update)
            EntityReference oldAccountRef = preImage?.GetAttributeValue<EntityReference>("parentaccountid");
            if (oldAccountRef != null && oldAccountRef.Id != Guid.Empty)
            {
                accountsToRecalculate.Add(oldAccountRef.Id);
                tracingService.Trace($"Conta anterior (PreImage): {oldAccountRef.Id}");
            }

            // 2. Conta atual/nova (Target -> PreImage -> Retrieve)
            EntityReference newAccountRef = null;

            if (targetOpportunity.Contains("parentaccountid"))
            {
                newAccountRef = targetOpportunity.GetAttributeValue<EntityReference>("parentaccountid");
                tracingService.Trace("Conta nova/atual obtida via Target.");
            }
            else if (oldAccountRef != null)
            {
                newAccountRef = oldAccountRef;
                tracingService.Trace("Conta mantida via PreImage.");
            }
            else
            {
                Guid oppId = targetOpportunity.Id != Guid.Empty ? targetOpportunity.Id : context.PrimaryEntityId;
                if (oppId != Guid.Empty)
                {
                    Entity oppDb = service.Retrieve("opportunity", oppId, new ColumnSet("parentaccountid"));
                    newAccountRef = oppDb.GetAttributeValue<EntityReference>("parentaccountid");
                    tracingService.Trace(newAccountRef != null
                        ? "Conta obtida via Retrieve."
                        : "Retrieve também retornou sem conta.");
                }
            }

            if (newAccountRef != null && newAccountRef.Id != Guid.Empty)
            {
                accountsToRecalculate.Add(newAccountRef.Id);
                tracingService.Trace($"Conta atual/nova: {newAccountRef.Id}");
            }

            if (accountsToRecalculate.Count == 0)
            {
                tracingService.Trace("OpportunityUpdateAccountTotalPlugin: Nenhuma conta vinculada para recalcular. Encerrando.");
                return;
            }

            foreach (Guid accountId in accountsToRecalculate)
            {
                AccountRevenueCalculator.Recalculate(service, tracingService, accountId);
            }

            tracingService.Trace("OpportunityUpdateAccountTotalPlugin: Concluído com sucesso.");
        }

        internal static class AccountRevenueCalculator
        {
            public static void Recalculate(IOrganizationService service, ITracingService tracingService, Guid accountId)
            {
                tracingService.Trace($"Calculando total para a Conta {accountId}.");

                QueryExpression query = new QueryExpression("opportunity")
                {
                    ColumnSet = new ColumnSet("estimatedvalue")
                };
                query.Criteria.AddCondition("parentaccountid", ConditionOperator.Equal, accountId);
                query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0); // 0 = Aberta

                EntityCollection opportunities = service.RetrieveMultiple(query);

                decimal totalAmount = 0m;

                foreach (Entity opp in opportunities.Entities)
                {
                    Money estimatedValue = opp.GetAttributeValue<Money>("estimatedvalue");
                    if (estimatedValue != null)
                    {
                        totalAmount += estimatedValue.Value;
                    }

                    tracingService.Trace($"Opp {opp.Id} -> estimatedvalue = {estimatedValue?.Value}");
                }

                tracingService.Trace($"Total encontrado = {totalAmount} em {opportunities.Entities.Count} oportunidades abertas.");

                Entity accountToUpdate = new Entity("account", accountId)
                {
                    ["revenue"] = new Money(totalAmount)
                };

                service.Update(accountToUpdate);
                tracingService.Trace($"Conta {accountId} atualizada com sucesso (revenue = {totalAmount}).");
            }
        }
    }
}
