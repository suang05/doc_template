using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenant;

public sealed class UpdateTenantCommandHandler(
    ITenantRepository tenantRepository,
    ISecretEncryptor secretEncryptor,
    IEgressRuntimePolicy egressRuntimePolicy,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateTenantCommand, TenantDto>
{
    public async Task<TenantDto> Handle(UpdateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindByIdAsync((TenantId)request.TenantId, cancellationToken)
            ?? throw NotFoundException.For<Tenant>(request.TenantId);

        var webhook = ResolveWebhookConfig(tenant, request);

        tenant.UpdateDetails(request.Name, webhook, request.AllowedEgressCidrs, timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        return tenant.ToDto();
    }

    private WebhookConfig? ResolveWebhookConfig(Tenant tenant, UpdateTenantCommand request)
    {
        if (request.ClearWebhook)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(request.WebhookCallbackUrl))
        {
            return PreserveExistingWebhook(tenant.WebhookConfig, request);
        }

        if (!Uri.TryCreate(request.WebhookCallbackUrl.Trim(), UriKind.Absolute, out var callbackUri))
        {
            throw DomainValidationException.InvalidFormat(nameof(request.WebhookCallbackUrl), request.WebhookCallbackUrl);
        }

        var encryptedSecret = !string.IsNullOrWhiteSpace(request.WebhookHmacSecret)
            ? secretEncryptor.Encrypt(request.WebhookHmacSecret)
            : tenant.WebhookConfig?.EncryptedHmacSecret
              ?? throw DomainValidationException.Required(nameof(request.WebhookHmacSecret));

        var enabled = request.WebhookEnabled ?? tenant.WebhookConfig?.IsEnabled ?? true;
        return WebhookConfig.Create(
            callbackUri,
            encryptedSecret,
            enabled,
            egressRuntimePolicy.AllowInsecureHttpWebhooks);
    }

    private WebhookConfig? PreserveExistingWebhook(WebhookConfig? existing, UpdateTenantCommand request)
    {
        if (existing is null)
        {
            return null;
        }

        var encryptedSecret = !string.IsNullOrWhiteSpace(request.WebhookHmacSecret)
            ? secretEncryptor.Encrypt(request.WebhookHmacSecret)
            : existing.EncryptedHmacSecret;

        return existing with
        {
            EncryptedHmacSecret = encryptedSecret,
            IsEnabled = request.WebhookEnabled ?? existing.IsEnabled,
        };
    }
}
