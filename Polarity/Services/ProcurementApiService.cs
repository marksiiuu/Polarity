using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class ProcurementApiService : ApiClientBase
    {
        public Task<List<PurchaseRequest>> GetRequestsAsync(string? status = null, int? branchId = null) =>
            GetAsync<List<PurchaseRequest>>(Tenant("procurement/requests") + Query(("status", status), ("branchId", branchId)));

        public Task<PurchaseRequest> CreateRequestAsync(CreatePurchaseRequestDto req) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant("procurement/requests"), req);

        public Task<PurchaseRequest> ApproveRequestAsync(int prId, string? remarks = null) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/approve"),
                new ApprovalDecisionRequest { Action = "Approve", Remarks = remarks });

        public Task<PurchaseRequest> RejectRequestAsync(int prId, string remarks) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/reject"),
                new ApprovalDecisionRequest { Action = "Reject", Remarks = remarks });

        public Task<PurchaseRequest> ReturnRequestAsync(int prId, string remarks) =>
            SendAsync<PurchaseRequest>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/return"),
                new ApprovalDecisionRequest { Action = "Return", Remarks = remarks });

        public Task<TransferPrResultDto> FulfillRequestFromMainBranchAsync(
            int prId, int? targetBranchId = null, string? assignedPersonnel = null, DateTime? scheduledDate = null, string? notes = null) =>
            SendAsync<TransferPrResultDto>(HttpMethod.Post, Tenant($"procurement/requests/{prId}/transfer-from-main"),
                new { TargetBranchId = targetBranchId, AssignedPersonnel = assignedPersonnel, ScheduledDate = scheduledDate, Notes = notes });

        public Task<List<PurchaseOrder>> GetOrdersAsync(string? status = null, string? search = null, int? branchId = null) =>
            GetAsync<List<PurchaseOrder>>(Tenant("procurement/orders") + Query(("status", status), ("search", search), ("branchId", branchId)));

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

        public Task<PurchaseOrder> RejectOrderAsync(int poId, string remarks) =>
            SendAsync<PurchaseOrder>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/reject"),
                new ApprovalDecisionRequest { Action = "Reject", Remarks = remarks });

        public Task<PurchaseOrder> ReturnOrderAsync(int poId, string remarks) =>
            SendAsync<PurchaseOrder>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/return"),
                new ApprovalDecisionRequest { Action = "Return", Remarks = remarks });

        public Task<GoodsReceipt> ReceiveGoodsAsync(int poId, ReceiveGoodsDto req) =>
            SendAsync<GoodsReceipt>(HttpMethod.Post, Tenant($"procurement/orders/{poId}/receive"), req);

        public Task<List<GoodsReceipt>> GetReceiptsAsync(int? branchId = null) =>
            GetAsync<List<GoodsReceipt>>(Tenant("procurement/receipts") + Query(("branchId", branchId)));
    }

    public class TransferPrResultDto
    {
        public List<DeliveryOrder> Deliveries { get; set; } = new();
        public string Message { get; set; } = "";
    }
}

