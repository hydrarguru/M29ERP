namespace M29.Contracts;

public record LoginRequest(string Email, string Password);

public record LoginResponse(string Token, UserDto User);
