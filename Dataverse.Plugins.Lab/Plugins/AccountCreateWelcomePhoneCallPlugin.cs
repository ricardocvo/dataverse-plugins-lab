using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System;

namespace Dataverse.Plugins.Lab.Plugins
{
    public class AccountCreateWelcomePhoneCallPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Implementação do método conforme necessário

            ITracingService tracingService = 
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if(context.Depth > 1)
            {
                tracingService.Trace("Plugin já foi executado, saindo.");
                return;
            }

            IOrganizationServiceFactory serviceFactory =
                (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));

            // Cria o serviço em nome do usuário que disparou a operação (ou use null para SYSTEM)
            IOrganizationService service = serviceFactory.CreateOrganizationService(context.UserId);

            if(context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity targetAccount)
            {

                if(targetAccount.LogicalName != "account" ||
                    !context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Em PostOperation de Create, o ID da nova Conta fica disponível em targetAccount.Id ou context.PrimaryEntityId
                Guid accountId = targetAccount.Id != Guid.Empty ? targetAccount.Id : context.PrimaryEntityId;

                if (accountId == Guid.Empty)
                {
                    tracingService.Trace("CreateWelcomePhoneCallPlugin: ID da conta não encontrado.");
                    return;
                }

                // Tenta obter o nome da conta e o telefone para montar um assunto/descrição mais útil
                string accountName = targetAccount.GetAttributeValue<string>("name");
                string accountPhone = targetAccount.GetAttributeValue<string>("telephone1");

                // Caso o nome não tenha vindo no Target por algum motivo, busca o registro salvo
                if (string.IsNullOrWhiteSpace(accountName))
                {
                    Entity retrievedAccount = service.Retrieve("account", accountId, new ColumnSet("name", "telephone1"));
                    accountName = retrievedAccount.GetAttributeValue<string>("name") ?? "Nova Conta";
                    accountPhone = accountPhone ?? retrievedAccount.GetAttributeValue<string>("telephone1");
                }

                // Monta a atividade do tipo Telefonema (phonecall)
                Entity phoneCall = new Entity("phonecall");
                phoneCall["subject"] = $"Ligação de boas-vindas - {accountName}";
                phoneCall["description"] = string.IsNullOrWhiteSpace(accountPhone)
                    ? $"Realizar contato inicial com a conta {accountName}."
                    : $"Realizar contato inicial com a conta {accountName} no telefone {accountPhone}.";

                if (!string.IsNullOrWhiteSpace(accountPhone))
                {
                    phoneCall["phonenumber"] = accountPhone;
                }

                // Vincula o Telefonema à Conta recém-criada via Referente (regardingobjectid)
                phoneCall["regardingobjectid"] = new EntityReference("account", accountId);

                tracingService.Trace($"CreateWelcomePhoneCallPlugin: Criando telefonema para a conta {accountId}.");

                Guid phoneCallId = service.Create(phoneCall);

                tracingService.Trace($"CreateWelcomePhoneCallPlugin: Telefonema criado com sucesso. ID: {phoneCallId}");
            }
        }
    }
}
