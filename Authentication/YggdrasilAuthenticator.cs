using StarLight_Core.Models.Authentication;
using StarLight_Core.Utilities;

namespace StarLight_Core.Authentication;

/// <summary>
/// 外置验证类
/// </summary>
/// <a href="https://wiki.conlux.studio/Authentication/Yggdrasil.html">查看文档</a>
public class YggdrasilAuthenticator : BaseAuthentication
{
    /// <summary>
    /// 外置验证器
    /// </summary>
    /// <param name="email"></param>
    /// <param name="password"></param>
    /// <a href="https://wiki.conlux.studio/Authentication/Yggdrasil.html">查看文档</a>
    public YggdrasilAuthenticator(string email, string password)
    {
        Url = "https://littleskin.cn/api/yggdrasil";
        Email = email;
        Password = password;
        ClientToken = Guid.NewGuid().ToString("D");
    }
    
    /// <summary>
    /// 外置验证器
    /// </summary>
    /// <param name="email"></param>
    /// <param name="password"></param>
    /// <param name="clientToken"></param>
    /// <a href="https://wiki.conlux.studio/Authentication/Yggdrasil.html">查看文档</a>
    public YggdrasilAuthenticator(string email, string password, string clientToken)
    {
        Url = "https://littleskin.cn/api/yggdrasil";
        Email = email;
        Password = password;
        ClientToken = clientToken;
    }
    
    /// <summary>
    /// 外置验证器
    /// </summary>
    /// <param name="url"></param>
    /// <param name="email"></param>
    /// <param name="password"></param>
    /// <param name="clientToken"></param>
    /// <a href="https://wiki.conlux.studio/Authentication/Yggdrasil.html">查看文档</a>
    public YggdrasilAuthenticator(string url, string email, string password, string? clientToken = null)
    {
        Url = url == "littleskin.cn" ? "https://littleskin.cn/api/yggdrasil" : url.TrimEnd('/'); // 保留原有 LittleSkin URL 兜底
        Email = email;
        Password = password;
        ClientToken = clientToken ?? Guid.NewGuid().ToString("D");
    }
    

    private string Url { get; set; }

    private string Email { get; }

    private string Password { get; }

    /// <summary>
    /// API 地址指示（ALI），部分皮肤站（如 BlessingSkin）可选择开启此项来指示真正的 API 地址
    /// </summary>
    /// <returns>API 地址（或原始 URL）</returns>
    private async Task ApiLocationIndicateAsync()
    {
        // 以下实现遵循 Authlib-Injector 的《启动器技术规范》
        // 参见 https://yushijinhun.github.io/authlib-injector/zh/%E5%90%AF%E5%8A%A8%E5%99%A8%E6%8A%80%E6%9C%AF%E8%A7%84%E8%8C%83.html

        var url = Url;

        if (string.IsNullOrEmpty(url))
        {
            return; // URL 为空，直接返回
        }
        if (!url.StartsWith("http://") && !url.StartsWith("https://"))
        {
            url = "https://" + url; // 加上协议（要求 HTTPS）
        }
        Url = url.TrimEnd('/');

        if (Uri.TryCreate(url, UriKind.Absolute, out var created))
        {
            if (created.AbsolutePath == "/api/yggdrasil")
            {
                return; // 是 API 地址，直接返回
            }
        }
        else
        {
            return; // URL 无效，直接返回
        }

        try
        {
            using (var client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(30);

                using var res = await client.GetAsync(url);
                if (res.Headers.TryGetValues("x-authlib-injector-api-location", out var location)) // 获取响应标头
                {
                    if (Uri.TryCreate(created, location.FirstOrDefault(), out var indicatedUrl))
                    {
                        Url = indicatedUrl.AbsoluteUri.TrimEnd('/');
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException) { }
    }

    /// <summary>
    /// 异步验证方法
    /// </summary>
    /// <param name="ali">是否使用 API 地址指示</param>
    /// <returns></returns>
    /// <a href="https://wiki.conlux.studio/authentication/yggdrasil.html">查看文档</a>
    public async ValueTask<IEnumerable<YggdrasilAccount>> YggdrasilAuthAsync(bool ali = false)
    {
        var requestJson = new
        {
            clientToken = IsValidUuid(ClientToken) ? ClientToken : Guid.NewGuid().ToString("D"),
            username = Email,
            password = Password,
            requestUser = false,
            agent = new
            {
                name = "Minecraft",
                version = 1
            }
        };

        if (ali)
        {
            await ApiLocationIndicateAsync();
        }
        var baseUrl = string.IsNullOrEmpty(Url) ? "https://littleskin.cn/api/yggdrasil" : Url;
        var requestUrl = $"{baseUrl}/authserver/authenticate";

        var postResponseContent =
            await HttpUtil.SendHttpPostRequest(requestUrl, requestJson.Serialize(), "application/json");

        var accountMessage = postResponseContent.ToJsonEntry<YggdrasilResponse>();
        if (accountMessage != null)
            return accountMessage.UserAccounts.Select(userAccount => new YggdrasilAccount
                {
                    AccessToken = accountMessage.AccessToken,
                    ClientToken = accountMessage.ClientToken,
                    Name = userAccount.Name,
                    Uuid = Guid.Parse(userAccount.Uuid).ToString(),
                    ServerUrl = Url,
                    Email = Email,
                    Password = Password
                })
                .ToList();
        // TODO: 错误处理机制
        throw new InvalidOperationException();
    }

    /// <summary>
    /// 异步刷新方法，用于刷新 AccessToken
    /// </summary>
    /// <param name="account">Yggdrasil 账户信息</param>
    /// <param name="ali">是否使用 API 地址指示</param>
    /// <returns>刷新后的 Yggdrasil 账号列表</returns>
    /// <exception cref="InvalidOperationException">刷新失败时抛出，并包含服务器返回的错误信息</exception>
    public async ValueTask<IEnumerable<YggdrasilAccount>> YggdrasilRefreshAsync(YggdrasilAccount account, bool ali = false)
    {
        var requestJson = new
        {
            accessToken = account.AccessToken,
            clientToken = account.ClientToken,
            requestUser = false
        };

        if (ali)
        {
            await ApiLocationIndicateAsync();
        }
        var baseUrl = string.IsNullOrEmpty(Url) ? "https://littleskin.cn/api/yggdrasil" : Url;
        var requestUrl = $"{baseUrl}/authserver/refresh";
        var postResponseContent = await HttpUtil.SendHttpPostRequest(requestUrl, requestJson.Serialize(), "application/json");
        var refreshedResponse = postResponseContent.ToJsonEntry<YggdrasilResponse>();

        if (refreshedResponse == null)
        {
            throw new InvalidOperationException("刷新失败：服务器返回的响应为空或无效");
        }

        // 5. 将响应数据映射到业务模型列表，处理方式与认证方法保持一致
        return refreshedResponse.UserAccounts.Select(userAccount => new YggdrasilAccount
            {
                AccessToken = refreshedResponse.AccessToken,
                ClientToken = refreshedResponse.ClientToken,
                Name = userAccount.Name,
                Uuid = Guid.Parse(userAccount.Uuid).ToString(),
                ServerUrl = Url,
                Email = Email,
                Password = Password
            })
            .ToList();
    }
}