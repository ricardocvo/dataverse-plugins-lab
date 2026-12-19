using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Dataverse.Plugins.Lab.PluginsSales
{
    public class OpportunitiesDeleteAccountTotalPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1)
            {
                tracingService.Trace($"OpportunityDeleteAccountTotalPlugin: Ignorado devido ao Depth = {context.Depth}.");
                return;
            }

            if (context.MessageName != "Delete" || context.PrimaryEntityName != "opportunity")
                return;

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            tracingService.Trace("OpportunityDeleteAccountTotalPlugin: Iniciando execução no Delete.");

            Entity preImage = context.PreEntityImages.Contains("PreImage")
                ? context.PreEntityImages["PreImage"] as Entity
                : null;

            EntityReference accountRef = preImage?.GetAttributeValue<EntityReference>("parentaccountid");

            if (accountRef == null || accountRef.Id == Guid.Empty)
            {
                tracingService.Trace("OpportunityDeleteAccountTotalPlugin: Oportunidade excluída sem Conta na PreImage. Encerrando.");
                return;
            }

            AccountRevenueCalculator.Recalculate(service, tracingService, accountRef.Id);
            tracingService.Trace("OpportunityDeleteAccountTotalPlugin: Concluído com sucesso.");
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
