using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xrm.Sdk;

namespace Dataverse.Plugins.Lab.Plugins
{
    public class AccountValidateAccountPhonePlugin : IPlugin    
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            // Implementação padrão vazia
            ITracingService tracingService = 
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context = 
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            tracingService.Trace("AccountValidateAccountPhonePlugin: Início da execução do plugin.");

            if(context.InputParameters.Contains("Target") && context.InputParameters["Target"] is Entity entity)
            {
                // Garante que o plugin está rodando na tabela Account
                if (entity.LogicalName != "account")
                    return;
                
                string phoneNumber = null;

                // CENÁRIO 1: Criação de Conta (Create)
                if (context.MessageName.Equals("Create", StringComparison.OrdinalIgnoreCase))
                {
                    if (entity.Contains("telephone1"))
                    {
                        phoneNumber = entity.GetAttributeValue<string>("telephone1");
                    }
                }

                // CENÁRIO 2: Atualização de Conta (Update)
                else if (context.MessageName.Equals("Update", StringComparison.OrdinalIgnoreCase))
                {
                    // Se o usuário alterou o telefone neste salvamento, pegamos o valor novo do Target
                    if (entity.Contains("telephone1"))
                    {
                        phoneNumber = entity.GetAttributeValue<string>("telephone1");
                    }
                    // Se o usuário NÃO mexeu no telefone agora, buscamos o que já estava no banco via Pre-Image
                    else if (context.PreEntityImages.Contains("PreImage") && context.PreEntityImages["PreImage"] is Entity preImage)
                    {
                        phoneNumber = preImage.GetAttributeValue<string>("telephone1");
                    }
                }

                // Validação final única para Create e Update
                if (string.IsNullOrWhiteSpace(phoneNumber))
                {
                    tracingService.Trace("ValidateAccountPhonePlugin: Telefone inválido ou ausente. Bloqueando.");
                    throw new InvalidPluginExecutionException("O campo Telefone Principal é obrigatório para salvar a Conta.");
                }
            }

            tracingService.Trace("AccountValidateAccountPhonePlugin: Telefone não informado na criação");
         
        }
    }
}
