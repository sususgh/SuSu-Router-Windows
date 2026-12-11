(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const api = () => window.SuSuAdminAPI;
  let dhcpSections = {};
  let dnsSectionName = null;
  let awaitingConfirm = false;

  function message(value) { $('admin-message').textContent = value; }
  function sectionMap(result) {
    const values = result && result.values ? result.values : result;
    return values && typeof values === 'object' ? values : {};
  }
  function sectionsOf(result) {
    const root = sectionMap(result);
    return Object.entries(root).flatMap(([key, value]) => {
      if (!value || typeof value !== 'object') return [];
      if (value['.type']) return [{ sectionId: value['.name'] || key, ...value }];
      return Object.entries(value).filter(([, v]) => v && v['.type'])
        .map(([name, v]) => ({ sectionId: v['.name'] || name, ...v }));
    });
  }
  async function load() {
    const [dhcp, leases] = await Promise.all([
      api().getConfig('dhcp'),
      api().getLeases().catch(() => null)
    ]);
    dhcpSections = sectionMap(dhcp);
    const sections = sectionsOf(dhcp);
    const hosts = sections.filter(s => s['.type'] === 'host');
    const leaseList = $('lease-list');
    leaseList.replaceChildren();
    if (!hosts.length) leaseList.textContent = '尚无静态绑定';
    for (const host of hosts) {
      const row = document.createElement('div');
      row.className = 'admin-entry';
      const label = document.createElement('span');
      label.textContent = [host.name, host.mac || '-', host.ip || '-'].join(' · ');
      const remove = document.createElement('button');
      remove.type = 'button';
      remove.className = 'secondary';
      const edit = document.createElement('button');
      edit.type = 'button';
      edit.className = 'secondary';
      edit.textContent = '编辑';
      edit.addEventListener('click', async () => {
        const name = prompt('设备名称', host.name || '');
        if (name === null) return;
        const mac = prompt('MAC 地址', host.mac || '');
        if (mac === null) return;
        const ip = prompt('固定 IPv4 地址', host.ip || '');
        if (ip === null) return;
        try {
          await api().editStaticLease(host.sectionId, { name: name.trim(), mac: mac.trim(), ip: ip.trim() });
          await load();
          message('静态绑定修改已暂存，请应用配置。');
        } catch (e) { message(e.message); }
      });
      remove.textContent = '删除';
      remove.addEventListener('click', async () => {
        if (!confirm('删除静态绑定 ' + (host.name || host.mac) + '？需再应用配置才会生效。')) return;
        try {
          await api().deleteSection('dhcp', host.sectionId);
          await load();
          message('绑定已暂存删除，请应用配置。');
        } catch (e) { message(e.message); }
      });
      row.append(label, edit, remove);
      leaseList.appendChild(row);
    }
    const dns = sections.find(s => s['.type'] === 'dnsmasq');
    dnsSectionName = dns ? dns.sectionId : null;
    $('dns-upstreams').value = dns && Array.isArray(dns.server) ? dns.server.join('\n') :
      (dns && dns.server ? String(dns.server) : '');
    $('dns-current').textContent = dns ? '配置段：' + dnsSectionName : '未找到 dnsmasq 配置段';
    const leaseRows = leases && (leases.device || leases.leases || leases);
    $('dynamic-leases').textContent = Array.isArray(leaseRows) && leaseRows.length
      ? leaseRows.map(x => [x.hostname || x.name || '未知设备', x.ip || '-', x.mac || '-', x.expires || ''].join(' · ')).join('\n')
      : '暂无动态租约或当前系统未提供租约查询接口';
    message('配置读取成功。修改后先暂存，再确认应用。');
  }

  async function addBinding() {
    const name = $('lease-name').value.trim();
    const mac = $('lease-mac').value.trim().toLowerCase();
    const ip = $('lease-ip').value.trim();
    if (!/^[a-zA-Z0-9][a-zA-Z0-9_-]{0,62}$/.test(name)) throw new Error('设备名称格式无效');
    if (!/^([0-9a-f]{2}:){5}[0-9a-f]{2}$/.test(mac)) throw new Error('MAC 地址格式无效');
    const existing = sectionsOf({ values: dhcpSections }).filter(s => s['.type'] === 'host');
    if (existing.some(s => String(s.mac || '').toLowerCase() === mac)) throw new Error('该 MAC 已存在静态绑定');
    if (existing.some(s => String(s.ip || '') === ip)) throw new Error('该 IPv4 地址已被静态绑定');
    const octets = ip.split('.');
    if (octets.length !== 4 || octets.some(x => !/^\d{1,3}$/.test(x) || Number(x) > 255) ||
        octets.some(x => Number(x) === 0) || Number(octets[0]) >= 224) throw new Error('IPv4 地址格式无效');
    const result = await api().addSection('dhcp', 'host');
    const section = result && (result.section || result.name);
    if (!section) throw new Error('路由器未返回新配置段名称');
    await api().setOption('dhcp', section, 'name', name);
    await api().setOption('dhcp', section, 'mac', mac);
    await api().setOption('dhcp', section, 'ip', ip);
    message('静态绑定已暂存，尚未应用。');
    await load();
  }

  async function saveDns() {
    const servers = $('dns-upstreams').value.split(/\r?\n/).map(x => x.trim()).filter(Boolean);
    if (servers.some(x => x.length > 255 || !/^[a-zA-Z0-9:._/#%-]+$/.test(x))) {
      throw new Error('DNS 上游格式无效；请填写 IP 地址或 dnsmasq server 格式');
    }
    let section = dnsSectionName;
    if (!section) {
      const result = await api().addSection('dhcp', 'dnsmasq');
      section = result && (result.section || result.name);
      if (!section) throw new Error('无法创建 dnsmasq 配置段');
      dnsSectionName = section;
    }
    await api().setOption('dhcp', section, 'server', servers);
    message('DNS 上游已暂存，尚未应用。');
    await load();
  }

  async function apply() {
    if (!confirm('即将应用已提交的网络配置。DHCP/DNS 服务可能短暂重载，是否继续？')) return;
    await api().apply(60);
    awaitingConfirm = true;
    $('admin-apply-msg').textContent = '配置正在应用，60 秒内请确认网络正常；否则路由器会自动回滚。';
    $('admin-confirm').hidden = false;
  }

  $('admin-login-btn').addEventListener('click', async () => {
    try {
      $('admin-login-btn').disabled = true;
      await api().login($('admin-user').value, $('admin-password').value);
      $('admin-password').value = '';
      $('admin-login').hidden = true;
      $('admin-workspace').hidden = false;
      await load();
    } catch (e) { message(e.message); }
    finally { $('admin-login-btn').disabled = false; }
  });
  $('admin-logout').addEventListener('click', async () => {
    try { await api().logout(); } catch (_) {}
    $('admin-workspace').hidden = true;
    $('admin-login').hidden = false;
    message('已退出管理会话');
  });
  $('admin-refresh').addEventListener('click', () => load().catch(e => message(e.message)));
  $('lease-add').addEventListener('click', () => addBinding().catch(e => message(e.message)));
  $('dns-save').addEventListener('click', () => saveDns().catch(e => message(e.message)));
  $('admin-confirm').addEventListener('click', async () => {
    try {
      if (!awaitingConfirm) return;
      await api().confirm();
      awaitingConfirm = false;
      $('admin-confirm').hidden = true;
      $('admin-apply-msg').textContent = '已确认配置正常，自动回滚保护已解除。';
    } catch (e) { $('admin-apply-msg').textContent = e.message; }
  });
  $('admin-apply').addEventListener('click', () => apply().catch(e => {
    $('admin-apply-msg').textContent = e.message;
  }));
})();
