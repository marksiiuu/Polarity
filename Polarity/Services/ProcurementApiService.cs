using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class ProcurementApiService : ApiClientBase
    {
        public Task<List<PurchaseRequest>> GetRequestsAsync(string? status = null) =>
            GetAsync<List<PurchaseRequest>>(Tenant("procurement/requests") + Query(("status", status)));

        public Task<PurchaseRequest> CreateRequestAsync(CreatePurchaseRequestDto req) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant("procurement/requests"), req);

        public Task<PurchaseRequest> ApproveRequestAsync(int prId) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/approve"));

        public Task<PurchaseRequest> RejectRequestAsync(int prId) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/reject"));

        public Task<List<PurchaseOrder>> GetOrdersAsync(string? status = null, string? search = null) =>
            GetAsync<List<PurchaseOrder>>(Tenant("procurement/orders") + Query(("status", status), ("search", search)));

        public Task<PurchaseOrderDetailDto> GetOrderAsync(int poId) =>
            GetAsync<PurchaseOrderDetailDto>(Tenant($"procurement/orders/{poId}"));

        public Task<PurchaseOrder> CreateOrderAsync(CreatePurchaseOrderDto req) =>
            SendAsync<PurchaseOrder>(HttpMethod.Post, Tenant("procurement/orders"), req);

        public Task<ApprovePurchaseOrderResultDto> ApproveOrderAsync(int poId, ApprovePurchaseOrderDto? req = null) =>
            SendAsync<ApprovePurchaseOrderResultDto>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/approve"),
                req ?? new ApprovePurchaseOrderDto());

        public Task<ApprovePurchaseOrderResultDto> DispatchOrderDeliveryAsync(int poId, ApprovePurchaseOrderDto? req = null) =>
            SendAsync<ApprovePurchaseOrderResultDto>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/dispatch-delivery"),
                req ?? new ApprovePurchaseOrderDto());

        public Task<PurchaseOrder> CancelOrderAsync(int poId, string reason) =>
            SendAsync<PurchaseOrder>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/cancel"),
                new VoidSaleRequest { Reason = reason });

        public Task<GoodsReceipt> ReceiveGoodsAsync(int poId, ReceiveGoodsDto req) =>
            SendAsync<GoodsReceipt>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/receive"), req);

        public Task<List<GoodsReceipt>> GetReceiptsAsync() =>
            GetAsync<List<GoodsReceipt>>(Tenant("procurement/receipts"));
    }
}

