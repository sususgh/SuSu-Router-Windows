/* Same-origin authenticated rpcd/ubus client. No password/session persistence. */
(() => {
  'use strict';
  const ALLOWED_CONFIGS = new Set(['network', 'dhcp', 'firewall', 'openvpn']);
  const UBUs_URL = '/ubus';
  const ALLOWED_CALLS = new Set([
    'dhcp.ipv4leases', 'dhcp.ipv6leases', 'dhcp.ipv6ra',
    'dnsmasq.get_leases', 'dnsmasq.delete_lease'
  ]);
  let sessionId = null;

  async function request(session, object, method, params) {
    const response = await fetch(UBUs_URL, {
      method: 'POST', credentials: 'same-origin', cache: 'no-store',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify([{ jsonrpc: '2.0', id: 1, method: 'call',
        params: [session || '00000000000000000000000000000000', object, method, params || {}] }])
    });
    if (!response.ok) throw new Error('管理接口 HTTP ' + response.status);
    const payload = await response.json();
    const item = Array.isArray(payload) ? payload[0] : payload;
    if (!item || item.error) throw new Error(item && item.error ? item.error.message : '管理接口响应无效');
    if (!Array.isArray(item.result) || item.result[0] !== 0) {
      const code = item.result && item.result[0];
      throw new Error('rpcd 调用失败：' + code);
    }
    return item.result[1];
  }

  function call(object, method, params) {
    if (!ALLOWED_CALLS.has(object + '.' + method)) throw new Error('不允许调用此 ubus 方法');
    if (!sessionId) throw new Error('请先登录路由器管理员账号');
    return request(sessionId, object, method, params);
  }
  function assertConfig(config) {
    if (!ALLOWED_CONFIGS.has(config)) throw new Error('不允许访问此 UCI 配置');
  }
  function assertName(value, label) {
    if (typeof value !== 'string' || !/^[A-Za-z0-9_][A-Za-z0-9_-]{0,62}$/.test(value)) {
      throw new Error(label + '格式无效');
    }
  }
  function assertIPv4(value) {
    if (typeof value !== 'string') throw new Error('IPv4 地址无效');
    const parts = value.split('.');
    if (parts.length !== 4 || parts.some(p => !/^\d{1,3}$/.test(p) || Number(p) > 255) ||
        parts.some(p => Number(p) === 0) || Number(parts[0]) >= 224) throw new Error('IPv4 地址无效');
  }
  function assertHostname(value) {
    if (typeof value !== 'string' || value.length > 253 ||
        !/^(?=.{1,253}$)([a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)(\.([a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?))*$/.test(value)) {
      throw new Error('主机名或域名格式无效');
    }
  }
  function assertValue(value) {
    if (!(['string', 'number', 'boolean'].includes(typeof value) ||
        (Array.isArray(value) && value.every(v => typeof v === 'string')))) {
      throw new Error('配置值必须是字符串、数字、布尔值或字符串数组');
    }
  }
  function sectionFrom(result) {
    const name = result && (result.section || result.name);
    if (typeof name !== 'string' || !/^[A-Za-z0-9_][A-Za-z0-9_-]{0,62}$/.test(name)) {
      throw new Error('路由器未返回有效配置段名称');
    }
    return name;
  }


  function configSections(result) {
    const root = result && result.values ? result.values : result;
    return Object.entries(root || {}).flatMap(([key, value]) => {
      if (!value || typeof value !== 'object') return [];
      if (value['.type']) return [{ section: value['.name'] || key, ...value }];
      return Object.entries(value).filter(([, item]) => item && item['.type'])
        .map(([name, item]) => ({ section: item['.name'] || name, ...item }));
    });
  }
  function assertCidr(value) {
    if (typeof value !== 'string' || value.length > 64) throw new Error('IP/CIDR 格式无效');
    const parts = value.split('/');
    if (parts.length !== 2 || !/^\d{1,3}$/.test(parts[1])) throw new Error('IP/CIDR 格式无效');
    const prefix = Number(parts[1]);
    if (parts[0].includes(':')) {
      const address = parts[0];
      if (!/^[0-9a-fA-F:]+$/.test(address) || address.split(':').length < 3 ||
          (address.match(/::/g) || []).length > 1 || prefix > 128) throw new Error('IPv6 CIDR 格式无效');
    } else {
      const octets = parts[0].split('.');
      if (octets.length !== 4 || octets.some(p => !/^\d{1,3}$/.test(p) || Number(p) > 255) || prefix > 32) {
        throw new Error('IPv4 CIDR 格式无效');
      }
    }
  }
  function assertWireGuardKey(value, label) {
    if (typeof value !== 'string' || !/^[A-Za-z0-9+/]{43}=$/.test(value)) {
      throw new Error(label + '必须是 32 字节 WireGuard Base64 密钥');
    }
  }

  async function login(username, password) {
    if (typeof username !== 'string' || !username.trim() ||
        typeof password !== 'string' || !password) throw new Error('请输入用户名和密码');
    const result = await request(null, 'session', 'login',
      { username: username.trim(), password, timeout: 300 });
    if (!result || !result.ubus_rpc_session) throw new Error('登录失败，请检查账号、密码及 rpcd ACL');
    sessionId = result.ubus_rpc_session;
    return { expiresIn: result.timeout || 300 };
  }
  async function logout() {
    const old = sessionId;
    sessionId = null;
    if (old) await request(old, 'session', 'destroy', {});
  }
  async function getConfig(config) {
    assertConfig(config);
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'get', { config });
  }
  async function setOption(config, section, option, value) {
    assertConfig(config); assertName(section, '配置段'); assertName(option, '配置项'); assertValue(value);
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'set',
      { config, section, values: { [option]: Array.isArray(value) ? value : String(value) } });
  }
  async function addSection(config, type, name) {
    assertConfig(config); assertName(type, '配置段类型');
    if (name !== undefined) assertName(name, '配置段名称');
    if (!sessionId) throw new Error('请先登录');
    const params = { config, type };
    if (name) params.name = name;
    return request(sessionId, 'uci', 'add', params);
  }
  async function deleteSection(config, section) {
    assertConfig(config); assertName(section, '配置段');
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'delete', { config, section });
  }
  async function commit(config) {
    assertConfig(config);
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'commit', { config });
  }
  async function apply(timeout = 60) {
    if (!sessionId) throw new Error('请先登录');
    if (!Number.isInteger(timeout) || timeout < 10 || timeout > 90) {
      throw new Error('应用超时时间必须在 10 到 90 秒之间');
    }
    return request(sessionId, 'uci', 'apply', { timeout });
  }
  async function confirm() {
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'confirm', {});
  }
  async function rollback() {
    if (!sessionId) throw new Error('请先登录');
    return request(sessionId, 'uci', 'rollback', {});
  }

  async function getLeases() {
    try { return await call('dnsmasq', 'get_leases', {}); }
    catch (error) {
      if (/rpcd 调用失败|not found|method/i.test(error.message)) return call('dhcp', 'ipv4leases', {});
      throw error;
    }
  }
  async function getIPv6Leases() { return call('dhcp', 'ipv6leases', {}); }
  async function getIPv6RA() { return call('dhcp', 'ipv6ra', {}); }
  async function releaseLease(ip) {
    assertIPv4(ip);
    return call('dnsmasq', 'delete_lease', { ip });
  }

  async function addStaticLease({ name, mac, ip }) {
    assertHostname(name);
    if (typeof mac !== 'string' || !/^([0-9a-f]{2}:){5}[0-9a-f]{2}$/i.test(mac)) throw new Error('MAC 地址格式无效');
    assertIPv4(ip);
    const result = await addSection('dhcp', 'host');
    const section = sectionFrom(result);
    await setOption('dhcp', section, 'name', name);
    await setOption('dhcp', section, 'mac', mac.toLowerCase());
    await setOption('dhcp', section, 'ip', ip);
    return { section };
  }
  async function editStaticLease(section, values) {
    assertName(section, '配置段');
    const allowed = new Set(['name', 'mac', 'ip', 'duid', 'hostid', 'dns']);
    for (const [key, value] of Object.entries(values || {})) {
      if (!allowed.has(key)) throw new Error('不允许修改此 DHCP 字段：' + key);
      if (key === 'name') assertHostname(value);
      if (key === 'mac' && !/^([0-9a-f]{2}:){5}[0-9a-f]{2}$/i.test(value)) throw new Error('MAC 地址格式无效');
      if (key === 'ip') assertIPv4(value);
      await setOption('dhcp', section, key, value);
    }
    return { section, staged: true };
  }

  async function setDnsCacheSize(size) {
    if (!Number.isInteger(size) || size < 0 || size > 100000) throw new Error('DNS 缓存容量须为 0–100000');
    const config = await getConfig('dhcp');
    const root = config && config.values ? config.values : config;
    const entries = Object.entries(root || {});
    const dnsmasq = entries.find(([, v]) => v && v['.type'] === 'dnsmasq');
    if (!dnsmasq) throw new Error('未找到 dnsmasq 配置段');
    const section = dnsmasq[1]['.name'] || dnsmasq[0];
    await setOption('dhcp', section, 'cachesize', size);
    return { section, cachesize: size, staged: true };
  }
  async function addDnsRecord(hostname, ip) {
    assertHostname(hostname); assertIPv4(ip);
    const result = await addSection('dhcp', 'domain');
    const section = sectionFrom(result);
    await setOption('dhcp', section, 'name', hostname);
    await setOption('dhcp', section, 'ip', ip);
    return { section, staged: true };
  }
  async function addDnsmasqServer(server) {
    if (typeof server !== 'string' || server.length > 255 ||
        !/^[a-zA-Z0-9:._/#%-]+$/.test(server)) throw new Error('DNS 上游格式无效');
    const config = await getConfig('dhcp');
    const root = config && config.values ? config.values : config;
    const dnsmasq = Object.entries(root || {}).find(([, v]) => v && v['.type'] === 'dnsmasq');
    if (!dnsmasq) throw new Error('未找到 dnsmasq 配置段');
    const section = dnsmasq[1]['.name'] || dnsmasq[0];
    const current = dnsmasq[1].server;
    const servers = Array.isArray(current) ? current.slice() : (current ? [String(current)] : []);
    if (!servers.includes(server)) servers.push(server);
    await setOption('dhcp', section, 'server', servers);
    return { section, servers, staged: true };
  }

  async function setIPv6Dhcp(interfaceSection, options) {
    assertName(interfaceSection, '接口配置段');
    const allowed = new Set(['ra', 'dhcpv6', 'ndp', 'ra_management', 'ra_default', 'ra_slaac', 'ra_dns', 'dns']);
    for (const [key, value] of Object.entries(options || {})) {
      if (!allowed.has(key)) throw new Error('不允许修改此 IPv6 字段：' + key);
      assertValue(value);
      await setOption('dhcp', interfaceSection, key, value);
    }
    return { section: interfaceSection, staged: true };
  }
  async function addBridgeVlan(deviceSection, vlanId, ports) {
    assertName(deviceSection, '网桥设备配置段');
    if (!Number.isInteger(vlanId) || vlanId < 1 || vlanId > 4094) throw new Error('VLAN ID 必须为 1–4094');
    if (!Array.isArray(ports) || !ports.length || ports.some(p => typeof p !== 'string' || !/^[A-Za-z0-9_.:-]{1,32}([*:])?$/.test(p))) {
      throw new Error('VLAN 端口列表无效');
    }
    const bridge = configSections(await getConfig('network')).find(item =>
      item['.type'] === 'device' && item.name === deviceSection && item.type === 'bridge'
    );
    if (!bridge) throw new Error('未找到同名网桥设备，或该设备不是 type=bridge；请先在网络设备中建立网桥');
    await setOption('network', bridge.section, 'vlan_filtering', '1');
    const result = await addSection('network', 'bridge-vlan');
    const section = sectionFrom(result);
    await setOption('network', section, 'device', deviceSection);
    await setOption('network', section, 'vlan', vlanId);
    await setOption('network', section, 'ports', ports);
    return { section, staged: true };
  }

  async function addFirewallRedirect({ name, src = 'wan', dest, src_dport, dest_ip, dest_port, proto = 'tcp' }) {
    assertHostname(name);
    assertName(src, '源区域'); assertName(dest, '目标区域');
    assertIPv4(dest_ip);
    const port = v => Number.isInteger(Number(v)) && Number(v) >= 1 && Number(v) <= 65535;
    if (!port(src_dport) || !port(dest_port)) throw new Error('端口范围必须为 1–65535');
    if (!['tcp', 'udp', 'tcp udp', 'all'].includes(proto)) throw new Error('协议无效');
    const result = await addSection('firewall', 'redirect');
    const section = sectionFrom(result);
    const fields = { name, src, dest, src_dport: String(src_dport), dest_ip, dest_port: String(dest_port), proto, target: 'DNAT' };
    for (const [key, value] of Object.entries(fields)) await setOption('firewall', section, key, value);
    return { section, staged: true };
  }
  async function addFirewallRule({ name, src, dest, dest_port, proto = 'tcp', target = 'ACCEPT' }) {
    assertHostname(name); assertName(src, '源区域');
    if (dest) assertName(dest, '目标区域');
    if (dest_port !== undefined && (!Number.isInteger(Number(dest_port)) || Number(dest_port) < 1 || Number(dest_port) > 65535)) {
      throw new Error('目标端口范围无效');
    }
    if (!['tcp', 'udp', 'tcp udp', 'icmp', 'all'].includes(proto)) throw new Error('协议无效');
    if (!['ACCEPT', 'REJECT', 'DROP'].includes(target)) throw new Error('防火墙动作无效');
    const result = await addSection('firewall', 'rule');
    const section = sectionFrom(result);
    const fields = { name, src, proto, target };
    if (dest) fields.dest = dest;
    if (dest_port !== undefined) fields.dest_port = String(dest_port);
    for (const [key, value] of Object.entries(fields)) await setOption('firewall', section, key, value);
    return { section, staged: true };
  }

  async function createWireGuardInterface({ name, private_key, addresses, listen_port }) {
    assertName(name, 'WireGuard 接口名');
    assertWireGuardKey(private_key, 'WireGuard 私钥');
    if (!Array.isArray(addresses) || !addresses.length || addresses.some(a => { try { assertCidr(a); return false; } catch (_) { return true; } })) throw new Error('WireGuard 地址无效');
    if (listen_port !== undefined && (!Number.isInteger(listen_port) || listen_port < 1 || listen_port > 65535)) throw new Error('监听端口无效');
    const result = await addSection('network', 'interface', name);
    const section = sectionFrom(result);
    await setOption('network', section, 'proto', 'wireguard');
    await setOption('network', section, 'private_key', private_key);
    await setOption('network', section, 'addresses', addresses);
    if (listen_port !== undefined) await setOption('network', section, 'listen_port', listen_port);
    return { section, staged: true };
  }
  async function addWireGuardPeer(interfaceName, { public_key, allowed_ips, endpoint_host, endpoint_port, persistent_keepalive = 25 }) {
    assertName(interfaceName, 'WireGuard 接口名');
    assertWireGuardKey(public_key, 'WireGuard 公钥');
    if (!Array.isArray(allowed_ips) || !allowed_ips.length || allowed_ips.some(a => { try { assertCidr(a); return false; } catch (_) { return true; } })) throw new Error('Allowed IPs 无效');
    if (!Number.isInteger(persistent_keepalive) || persistent_keepalive < 0 || persistent_keepalive > 65535) throw new Error('Persistent Keepalive 必须为 0–65535 秒');
    const interfaces = configSections(await getConfig('network'));
    if (!interfaces.some(item => item.section === interfaceName && item['.type'] === 'interface' && item.proto === 'wireguard')) throw new Error('请先创建同名 WireGuard 接口');
    if (endpoint_host !== undefined && (typeof endpoint_host !== 'string' || endpoint_host.length > 253 || !/^[A-Za-z0-9.:-]+$/.test(endpoint_host))) throw new Error('Peer endpoint 主机名或 IP 无效');
    if (endpoint_port !== undefined && (!Number.isInteger(endpoint_port) || endpoint_port < 1 || endpoint_port > 65535)) throw new Error('Peer 端口无效');
    const result = await addSection('network', 'wireguard_' + interfaceName);
    const section = sectionFrom(result);
    const fields = { public_key, allowed_ips, persistent_keepalive };
    if (endpoint_host) fields.endpoint_host = endpoint_host;
    if (endpoint_port) fields.endpoint_port = endpoint_port;
    for (const [key, value] of Object.entries(fields)) await setOption('network', section, key, value);
    return { section, staged: true };
  }
  async function addOpenVpnInstance(name, configPath, enabled = 0) {
    assertName(name, 'OpenVPN 实例名');
    if (typeof configPath !== 'string' || !/^\/etc\/openvpn\/[A-Za-z0-9_.-]+\.conf$/.test(configPath)) {
      throw new Error('OpenVPN 配置文件必须位于 /etc/openvpn/ 且使用 .conf 后缀');
    }
    const result = await addSection('openvpn', 'openvpn', name);
    const section = sectionFrom(result);
    await setOption('openvpn', section, 'config', configPath);
    await setOption('openvpn', section, 'enabled', enabled ? '1' : '0');
    return { section, staged: true };
  }


  async function configureIPv6(interfaceName, options = {}) {
    assertName(interfaceName, '网络接口名称');
    const allowed = new Set(['ra', 'dhcpv6', 'ndp', 'ra_management', 'ra_slaac', 'ra_flags']);
    for (const [key, value] of Object.entries(options)) {
      if (!allowed.has(key)) throw new Error('不允许修改此 IPv6 字段：' + key);
      if (key === 'ra' && !['disabled', 'server', 'relay', 'hybrid'].includes(value)) throw new Error('RA 模式无效');
      if (key === 'dhcpv6' && !['disabled', 'server', 'relay', 'hybrid'].includes(value)) throw new Error('DHCPv6 模式无效');
      if (key === 'ndp' && !['disabled', 'server', 'relay', 'hybrid'].includes(value)) throw new Error('NDP 模式无效');
      if (key === 'ra_management' && !['0', '1', '2', 0, 1, 2].includes(value)) throw new Error('RA 管理标志无效');
      if (key === 'ra_slaac' && ![true, false, 0, 1, '0', '1'].includes(value)) throw new Error('SLAAC 开关无效');
      if (key === 'ra_flags' && (!Array.isArray(value) || value.some(v => !['managed-config', 'other-config', 'home-agent'].includes(v)))) throw new Error('RA flags 无效');
    }
    const sections = configSections(await getConfig('dhcp'));
    let section = sections.find(item => item['.type'] === 'dhcp' && item.interface === interfaceName);
    if (!section) {
      const created = await addSection('dhcp', 'dhcp');
      const name = sectionFrom(created);
      await setOption('dhcp', name, 'interface', interfaceName);
      section = { section: name };
    }
    for (const [key, value] of Object.entries(options)) await setOption('dhcp', section.section, key, value);
    return { section: section.section, interface: interfaceName, staged: true };
  }

  async function setPortIsolation(portName, enabled) {
    assertName(portName, '网桥端口名称');
    if (typeof enabled !== 'boolean') throw new Error('端口隔离开关必须为布尔值');
    const sections = configSections(await getConfig('network'));
    let section = sections.find(item => item['.type'] === 'device' && item.name === portName);
    if (!section) {
      const created = await addSection('network', 'device');
      const name = sectionFrom(created);
      await setOption('network', name, 'name', portName);
      section = { section: name };
    }
    await setOption('network', section.section, 'isolated', enabled ? '1' : '0');
    return { section: section.section, port: portName, isolated: enabled, staged: true };
  }

  async function setZoneMasquerade(zoneName, enabled) {
    assertName(zoneName, '防火墙区域');
    if (typeof enabled !== 'boolean') throw new Error('NAT 开关必须为布尔值');
    const sections = configSections(await getConfig('firewall'));
    const zone = sections.find(item => item['.type'] === 'zone' && item.name === zoneName);
    if (!zone) throw new Error('未找到防火墙区域：' + zoneName);
    await setOption('firewall', zone.section, 'masq', enabled ? '1' : '0');
    return { section: zone.section, zone: zoneName, masquerade: enabled, staged: true };
  }

  window.SuSuAdminAPI = Object.freeze({
    login, logout, getConfig, setOption, addSection, deleteSection, commit, apply, confirm, rollback,
    getLeases, getIPv6Leases, getIPv6RA, releaseLease, addStaticLease, editStaticLease,
    setDnsCacheSize, addDnsRecord, addDnsmasqServer, setIPv6Dhcp, configureIPv6, addBridgeVlan, setPortIsolation, setZoneMasquerade,
    addFirewallRedirect, addFirewallRule, createWireGuardInterface, addWireGuardPeer, addOpenVpnInstance,
    isAuthenticated: () => Boolean(sessionId)
  });
})();
