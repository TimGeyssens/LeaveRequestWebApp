
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using static System.Net.WebRequestMethods;


namespace LeaveApp.Web
{


    public class AuthService
    {
        private readonly HttpClient _http;

        public AuthService(HttpClient http)
        {
            _http = http;
        }

        public async Task<bool> IsAuthenticatedAsync()
        {
            try
            {
                var response = await _http.GetAsync("/api/auth/me");
                return response.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }

        public async Task<string?> GetEmailAsync()
        {
            try
            {
                var me = await _http.GetFromJsonAsync<UserInfo>("/api/auth/me");
                return me?.Email ?? me?.UserName ?? me?.Name;
            }
            catch
            {
                return null;
            }
        }

        public async Task<UserInfo?> GetProfileAsync()
        {
            try { return await _http.GetFromJsonAsync<UserInfo>("/api/auth/me"); }
            catch { return null; }
        }

        public async Task<int> GetRoleLevelAsync()
        {
            try
            {
                var resp = await _http.GetFromJsonAsync<RoleLevelDto>("/api/user/role-level");
                return resp?.Level ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        public async Task LogoutAsync()
        {
            await _http.PostAsync("/api/auth/logout", null);
        }

        public async Task<bool> HasDepartmentsAsync()
        {
            try
            {
                var prefs = await _http.GetFromJsonAsync<List<UserWorkPreferenceDto>>("/api/user/preferences");
                return prefs != null && prefs.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        public sealed class UserInfo
        {
            public string? Email { get; set; }
            public string? UserName { get; set; }
            public string? Name { get; set; }
            public string? DisplayName { get; set; }
            public bool HasPhoto { get; set; }
        }

        private sealed class RoleLevelDto
        {
            public int Level { get; set; }
        }

        public sealed class UserWorkPreferenceDto
        {
            public int DepartmentID { get; set; }
            public int DayOfWeek { get; set; }
            public bool IsAvailable { get; set; }
        }
    }


}
