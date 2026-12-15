using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Dataverse.Plugins.Lab.PluginsSales
{
    public class OpportunitiesAccountCalculateTotalPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1)
            {
                tracingService.Trace($"CalculateAccountOpportunitiesTotalPlugin: Ignorado devido ao Depth = {context.Depth}.");
                return;
            }

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            tracingService.Trace("CalculateAccountOpportunitiesTotalPlugin: Iniciando execução.");

            if (context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity targetOpportunity)
            {
                if (targetOpportunity.LogicalName != "opportunity")
                    return;

                // 1. Descobrir qual é a Conta (parentaccountid) vinculada à Oportunidade
                EntityReference accountRef = null;

                if (targetOpportunity.Contains("parentaccountid"))
                {
                    accountRef = targetOpportunity.GetAttributeValue<EntityReference>("parentaccountid");
                    tracingService.Trace("Conta obtida via Target.");
                }
                else if (context.PreEntityImages.Contains("PreImage") &&
                         context.PreEntityImages["PreImage"] is Entity preImage &&
                         preImage.Contains("parentaccountid"))
                {
                    accountRef = preImage.GetAttributeValue<EntityReference>("parentaccountid");
                    tracingService.Trace("Conta obtida via PreImage.");
                }
                else
                {
                    tracingService.Trace("parentaccountid não veio no Target nem na PreImage. Consultando via Retrieve...");
                    Guid oppId = targetOpportunity.Id != Guid.Empty ? targetOpportunity.Id : context.PrimaryEntityId;

                    if (oppId != Guid.Empty)
                    {
                        Entity oppDb = service.Retrieve("opportunity", oppId, new ColumnSet("parentaccountid"));
                        accountRef = oppDb.GetAttributeValue<EntityReference>("parentaccountid");
                        tracingService.Trace(accountRef != null ? "Conta obtida via Retrieve." : "Retrieve também retornou sem conta.");
                    }
                }

                // Agora sim: valida DEPOIS de tentar Target, PreImage e Retrieve
                if (accountRef == null || accountRef.Id == Guid.Empty)
                {
                    tracingService.Trace("CalculateAccountOpportunitiesTotalPlugin: Oportunidade sem Conta vinculada. Encerrando.");
                    return;
                }

                Guid accountId = accountRef.Id;
                tracingService.Trace($"CalculateAccountOpportunitiesTotalPlugin: Calculando total para a Conta {accountId}.");

                // 2. Consultar todas as Oportunidades ABERTAS (statecode = 0) dessa Conta
                QueryExpression query = new QueryExpression("opportunity");
                query.ColumnSet = new ColumnSet("estimatedvalue");
                query.Criteria.AddCondition("parentaccountid", ConditionOperator.Equal, accountId);
                query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0); // 0 = Aberta (Open)

                EntityCollection opportunities = service.RetrieveMultiple(query);

                // 3. Somar os valores (tipo Money no Dataverse guarda o número dentro de .Value)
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

                tracingService.Trace($"CalculateAccountOpportunitiesTotalPlugin: Total encontrado = {totalAmount} em {opportunities.Entities.Count} oportunidades.");
            

                // 4. Atualizar o campo Receita Anual (revenue) da Conta com o valor somado
                Entity accountToUpdate = new Entity("account", accountId);
                accountToUpdate["revenue"] = new Money(totalAmount);

                service.Update(accountToUpdate);

                tracingService.Trace("CalculateAccountOpportunitiesTotalPlugin: Conta atualizada com sucesso.");
            }
        }
    }
}
