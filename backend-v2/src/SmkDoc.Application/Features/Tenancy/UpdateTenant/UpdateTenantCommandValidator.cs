using FluentValidation;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenant;

public sealed class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);

        When(x => !x.ClearWebhook && !string.IsNullOrWhiteSpace(x.WebhookCallbackUrl), () =>
        {
            RuleFor(x => x.WebhookCallbackUrl)
                .MaximumLength(500)
                .Must(url => !string.IsNullOrWhiteSpace(url)
                    && Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
                    && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)))
                .WithMessage("WebhookCallbackUrl must be a valid absolute HTTP(S) URI.");
        });

        When(x => !x.ClearWebhook && !string.IsNullOrWhiteSpace(x.WebhookHmacSecret), () =>
        {
            RuleFor(x => x.WebhookHmacSecret)
                .MinimumLength(16)
                .MaximumLength(512);
        });

        When(x => x.AllowedEgressCidrs is not null, () =>
        {
            RuleFor(x => x.AllowedEgressCidrs!)
                .Must(list => list.Count <= EgressCidrRules.MaxAllowedEntries)
                .WithMessage($"At most {EgressCidrRules.MaxAllowedEntries} CIDR entries are permitted.");

            RuleForEach(x => x.AllowedEgressCidrs!)
                .Must(EgressCidrRules.IsValidCidr)
                .WithMessage("Each CIDR must be a valid non-wildcard, non-loopback, non-link-local IP network (e.g. '10.20.0.0/16').");
        });
    }
}
