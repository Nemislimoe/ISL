namespace ISL.Application.Reviews;

public record SellerReviewsPageDto(List<SellerReviewDto> Items, int Total, int Page, int PageSize);