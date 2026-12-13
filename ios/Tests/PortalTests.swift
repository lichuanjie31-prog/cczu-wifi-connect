import XCTest
@testable import CCZUWiFi

/// 与安卓版 PortalTest.java 逐条对应。
final class PortalTests: XCTestCase {
    private func outcome(_ jsonp: String) -> Portal.Outcome? {
        Portal.parse(jsonp).map(Portal.classify)
    }

    func testClassifiesGatewayReplies() {
        XCTAssertEqual(outcome(#"dr1({"result":"1","msg":"认证成功"})"#), .success)
        XCTAssertEqual(outcome(#"dr1({"result":"0","ret_code":2,"msg":""})"#), .alreadyOnline)
        XCTAssertEqual(outcome(#"dr1({"result":"0","msg":"密码错误"})"#), .credentialError)
        XCTAssertEqual(outcome(#"dr1({"result":"0","msg":"系统繁忙"})"#), .failure)
        XCTAssertNil(Portal.parse("<html></html>"))
    }

    func testReadsEncodedMessages() {
        let gbk = String.Encoding(rawValue: CFStringConvertEncodingToNSStringEncoding(
            CFStringEncoding(CFStringEncodings.GB_18030_2000.rawValue)))
        XCTAssertEqual(Portal.decode("账号错误".data(using: gbk)!), "账号错误")
        XCTAssertEqual(Portal.decode("账号错误".data(using: .utf8)!), "账号错误")
        XCTAssertEqual(Portal.parse(#"({"msg":"密码"})"#)?.message, "密码")
        let b64 = Data("ldap auth error".utf8).base64EncodedString()
        XCTAssertEqual(Portal.parse(#"({"result":"0","msg":"\#(b64)"})"#)?.message, "ldap auth error")
    }

    func testEncodesCredentials() {
        let path = Portal.loginPath(account: ",b,13800000000", password: "a b&c+d",
                                    params: Portal.Params(ip: "172.29.1.2"), now: 5)
        XCTAssertTrue(path.contains("user_account=%2Cb%2C13800000000"))
        XCTAssertTrue(path.contains("user_password=a%20b%26c%2Bd&"))
        XCTAssertTrue(path.contains("wlan_user_ip=172.29.1.2&"))
        XCTAssertTrue(path.contains("callback=dr1005&"))
    }

    func testTrustsRedirectsFromTheCampusGatewayOnly() {
        var p = Portal.Params(ip: "10.0.0.2")
        Portal.applyRedirect(&p, url: "http://evil.example/a?wlanuserip=1.2.3.4&wlanacname=x")
        XCTAssertEqual(p.ip, "10.0.0.2")
        XCTAssertEqual(p.acName, Portal.acName)
        Portal.applyRedirect(&p, url: "http://\(Portal.host):1028/a79.htm?wlanuserip=172.29.9.9"
            + "&wlanusermac=F8:3D:C6:C3:BE:7E&wlanacname=ac2")
        XCTAssertEqual(p.ip, "172.29.9.9")
        XCTAssertEqual(p.mac, "f83dc6c3be7e")
        XCTAssertEqual(p.acName, "ac2")
    }

    func testAccountOrderMatchesDesktop() {
        XCTAssertEqual(Portal.accounts("138"), [",b,138", ",a,138", "138"])
    }
}
