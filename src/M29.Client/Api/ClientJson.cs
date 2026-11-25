using System.Text.Json;
using System.Text.Json.Serialization;
using M29.Contracts;

namespace M29.Client.Api;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(LoginResponse))]
[JsonSerializable(typeof(IReadOnlyList<UserDto>))]
[JsonSerializable(typeof(CreateUserRequest))]
[JsonSerializable(typeof(UpdateUserRequest))]
[JsonSerializable(typeof(IReadOnlyList<CustomerDto>))]
[JsonSerializable(typeof(SaveCustomerRequest))]
[JsonSerializable(typeof(IReadOnlyList<CategoryDto>))]
[JsonSerializable(typeof(SaveNameRequest))]
[JsonSerializable(typeof(IReadOnlyList<ColumnDto>))]
[JsonSerializable(typeof(ReorderRequest))]
[JsonSerializable(typeof(IReadOnlyList<JobDto>))]
[JsonSerializable(typeof(SaveJobRequest))]
[JsonSerializable(typeof(UpdateJobRequest))]
[JsonSerializable(typeof(MoveJobRequest))]
[JsonSerializable(typeof(IReadOnlyList<OfferDto>))]
[JsonSerializable(typeof(CreateOfferRequest))]
[JsonSerializable(typeof(UpdateOfferRequest))]
[JsonSerializable(typeof(SetOfferStatusRequest))]
[JsonSerializable(typeof(IReadOnlyList<TimeEntryDto>))]
[JsonSerializable(typeof(SaveTimeEntryRequest))]
[JsonSerializable(typeof(UpdateTimeEntryRequest))]
[JsonSerializable(typeof(IReadOnlyList<JobHoursDto>))]
[JsonSerializable(typeof(FileDto))]
[JsonSerializable(typeof(IReadOnlyList<FileDto>))]
[JsonSerializable(typeof(JobLinkDto))]
[JsonSerializable(typeof(IReadOnlyList<JobLinkDto>))]
[JsonSerializable(typeof(SaveJobLinkRequest))]
internal sealed partial class ClientJson : JsonSerializerContext;
