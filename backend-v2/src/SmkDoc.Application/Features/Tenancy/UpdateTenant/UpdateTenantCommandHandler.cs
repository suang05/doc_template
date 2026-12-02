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
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateTenantCommand, TenantDto>
{
    public async Task<TenantDto> Handle(UpdateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindByIdAsync((TenantId)request.TenantId, cancellationToken)
            ?? throw NotFoundException.For<Tenant>(request.TenantId);

        WebhookConfig? webhook = null;
        if (!string.IsNullOrWhiteSpace(request.WebhookCallbackUrl))
        {
            if (!Uri.TryCreate(request.WebhookCallbackUrl.Trim(), UriKind.Absolute, out var callbackUri))
            {
                throw DomainValidationException.InvalidFormat(nameof(request.WebhookCallbackUrl), request.WebhookCallbackUrl);
            }

            var encryptedSecret = !string.IsNullOrWhiteSpace(request.WebhookHmacSecret)
                ? secretEncryptor.Encrypt(request.WebhookHmacSecret)
                : tenant.WebhookConfig?.EncryptedHmacSecret
                  ?? throw DomainValidationException.Required(nameof(request.WebhookHmacSecret));

            webhook = WebhookConfig.Create(callbackUri, encryptedSecret, request.WebhookEnabled);
        }

        tenant.UpdateDetails(request.Name, webhook, request.AllowedEgressCidrs, timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        return tenant.ToDto();
    }
}
