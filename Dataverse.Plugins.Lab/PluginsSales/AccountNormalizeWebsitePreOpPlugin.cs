using System;
using Microsoft.Xrm.Sdk;

namespace Dataverse.Plugins.Lab.Plugins
{
    public class AccountNormalizeWebsitePreOpPlugin : IPlugin
    {
        public void Execute(IServiceProvider serviceProvider)
        {
            ITracingService tracingService =
                (ITracingService)serviceProvider.GetService(typeof(ITracingService));

            IPluginExecutionContext context =
                (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));

            if (context.Depth > 1)
            {
                tracingService.Trace($"AccountNormalizeWebsitePreOpPlugin: Ignorado devido ao Depth = {context.Depth}.");
                return;
            }

            if (context.PrimaryEntityName != "account" ||
                (context.MessageName != "Create" && context.MessageName != "Update"))
                return;

            if (!context.InputParameters.Contains("Target") ||
                !(context.InputParameters["Target"] is Entity targetAccount))
                return;

            if (!targetAccount.Contains("websiteurl"))
                return;

            string rawUrl = targetAccount.GetAttributeValue<string>("websiteurl");

            if (string.IsNullOrWhiteSpace(rawUrl))
                return;

            string trimmed = rawUrl.Trim();

            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                string normalized = "https://" + trimmed;
                targetAccount["websiteurl"] = normalized;
                tracingService.Trace($"AccountNormalizeWebsitePreOpPlugin: Ajustado '{rawUrl}' -> '{normalized}' no PreOperation.");
            }
        }
    }
}