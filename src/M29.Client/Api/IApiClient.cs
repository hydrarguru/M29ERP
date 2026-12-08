using M29.Contracts;

namespace M29.Client.Api;

public interface IApiClient
{
    event Action? Unauthorized;

    Task<LoginResponse> LoginAsync(LoginRequest request);

    UserDto? RestoreSession();

    void Logout();

    string ServerAddress { get; }

    Task<bool> IsServerReachableAsync();

    Task<IReadOnlyList<UserDto>> GetUsersAsync(bool activeOnly);

    Task<UserDto> CreateUserAsync(CreateUserRequest request);

    Task<UserDto> UpdateUserAsync(int id, UpdateUserRequest request);

    Task<IReadOnlyList<CustomerDto>> GetCustomersAsync();

    Task<CustomerDto> SaveCustomerAsync(int? id, SaveCustomerRequest request);

    Task DeleteCustomerAsync(int id);

    Task<CustomerDto> ArchiveCustomerAsync(int id);

    Task<CustomerDto> RestoreCustomerAsync(int id);

    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync();

    Task<CategoryDto> SaveCategoryAsync(int? id, SaveNameRequest request);

    Task DeleteCategoryAsync(int id);

    Task<IReadOnlyList<ActivityDto>> GetActivitiesAsync();

    Task<ActivityDto> SaveActivityAsync(int? id, SaveNameRequest request);

    Task DeleteActivityAsync(int id);

    Task<IReadOnlyList<ColumnDto>> GetColumnsAsync();

    Task<ColumnDto> SaveColumnAsync(int? id, SaveNameRequest request);

    Task<StorageStatusDto> GetStorageStatusAsync();

    Task<DatabaseStatusDto> GetDatabaseStatusAsync();

    Task<SettingsDto> GetSettingsAsync();

    Task<SettingsDto> SaveSettingsAsync(SettingsDto settings);

    Task<byte[]?> GetLogoAsync();

    Task UploadLogoAsync(byte[] content);

    Task DeleteLogoAsync();

    IBoardLive CreateBoardLive();

    Task<ColumnDto> SetColumnFlagsAsync(int id, SetColumnFlagsRequest request);

    Task DeleteColumnAsync(int id);

    Task ReorderColumnsAsync(ReorderRequest request);

    Task<IReadOnlyList<JobDto>> GetJobsAsync(int? customerId);

    Task<JobDto> CreateJobAsync(SaveJobRequest request);

    Task<JobDto> UpdateJobAsync(int id, UpdateJobRequest request);

    Task<JobDto> MoveJobAsync(int id, MoveJobRequest request);

    Task<IReadOnlyList<JobDto>> GetArchivedJobsAsync();

    Task<JobDto> ArchiveJobAsync(int id, int version);

    Task<JobDto> RestoreJobAsync(int id, int version);

    Task DeleteJobAsync(int id, bool deleteFolder);

    Task<IReadOnlyList<OfferDto>> GetOffersAsync(int jobId);

    Task<OfferDto> CreateOfferAsync(int jobId, CreateOfferRequest request);

    Task<OfferDto> UpdateOfferAsync(int id, UpdateOfferRequest request);

    Task<OfferDto> SetOfferStatusAsync(int id, SetOfferStatusRequest request);

    Task DeleteOfferAsync(int id, int version);

    Task<byte[]> GetOfferPdfAsync(int id);

    Task<IReadOnlyList<TimeEntryDto>> GetTimeEntriesAsync(int? userId, int? jobId, DateOnly? from, DateOnly? to);

    Task<TimeEntryDto> CreateTimeEntryAsync(SaveTimeEntryRequest request);

    Task<TimeEntryDto> UpdateTimeEntryAsync(int id, UpdateTimeEntryRequest request);

    Task DeleteTimeEntryAsync(int id, int version);

    Task<IReadOnlyList<JobHoursDto>> GetJobHoursAsync(int? jobId);

    Task<IReadOnlyList<FileDto>> GetFilesAsync(int jobId, string folder);

    Task<FileDto> UploadFileAsync(int jobId, string folder, string fileName, byte[] content);

    Task<byte[]> DownloadFileAsync(int jobId, string folder, string name);

    Task DeleteFileAsync(int jobId, string folder, string name);

    Task<IReadOnlyList<StorageItemDto>> BrowseAsync(string path);

    Task<byte[]> DownloadStorageFileAsync(string path);

    Task<IReadOnlyList<JobLinkDto>> GetLinksAsync(int jobId);

    Task<JobLinkDto> AddLinkAsync(int jobId, SaveJobLinkRequest request);

    Task DeleteLinkAsync(int id);

    Task<IReadOnlyList<SupplierQuoteDto>> GetSupplierQuotesAsync(int jobId);

    Task<SupplierQuoteDto> CreateSupplierQuoteAsync(int jobId, SaveSupplierQuoteRequest request);

    Task<SupplierQuoteDto> UpdateSupplierQuoteAsync(int id, UpdateSupplierQuoteRequest request);

    Task DeleteSupplierQuoteAsync(int id, int version);

    Task<IReadOnlyList<ExtraWorkDto>> GetExtraWorksAsync(int jobId);

    Task<ExtraWorkDto> CreateExtraWorkAsync(int jobId, SaveExtraWorkRequest request);

    Task<ExtraWorkDto> UpdateExtraWorkAsync(int id, UpdateExtraWorkRequest request);

    Task<ExtraWorkDto> SetExtraWorkStatusAsync(int id, SetExtraWorkStatusRequest request);

    Task DeleteExtraWorkAsync(int id, int version);

    Task<IReadOnlyList<ClaimDto>> GetClaimsAsync(int jobId);

    Task<ClaimDto> CreateClaimAsync(int jobId, SaveClaimRequest request);

    Task<ClaimDto> UpdateClaimAsync(int id, UpdateClaimRequest request);

    Task DeleteClaimAsync(int id, int version);

    Task<IReadOnlyList<StatusEntryDto>> GetStatusEntriesAsync(int jobId);

    Task<StatusEntryDto> CreateStatusEntryAsync(int jobId, SaveStatusEntryRequest request);

    Task<StatusEntryDto> UpdateStatusEntryAsync(int id, UpdateStatusEntryRequest request);

    Task DeleteStatusEntryAsync(int id, int version);

    Task<FileDto> UploadStatusImageAsync(int entryId, string fileName, byte[] content);

    Task<byte[]> DownloadStatusImageAsync(int entryId, string name);

    Task DeleteStatusImageAsync(int entryId, string name);

    Task<byte[]> CreateStatusReportAsync(int jobId, StatusReportRequest request);
}
