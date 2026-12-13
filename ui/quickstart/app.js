const $ = id => document.getElementById(id);
const history = { rx: [], tx: [] };
let previous = null;
let previousSampleTime = null;
let interfaces = [];
let networkState = [];

const fmt = n => {
  if (!Number.isFinite(n)) return '--';
  const units = ['B/s', 'KB/s', 'MB/s', 'GB/s'];
  let i = 0;
  while (n >= 1024 && i < units.length - 1) { n /= 1024; i++; }
  return n.toFixed(i ? 1 : 0) + ' ' + units[i];
};
const bytes = n => {
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  let i = 0;
  while (n >= 1024 && i < units.length - 1) { n /= 1024; i++; }
  return n.toFixed(i ? 1 : 0) + ' ' + units[i];
};
function path(values, max) {
  return values.map((value, i) => {
    const x = i / 59 * 900;
    const y = 220 - value / Math.max(max, 1) * 220;
    return (i ? 'L' : 'M') + x.toFixed(1) + ' ' + Math.max(2, Math.min(220, y)).toFixed(1);
  }).join(' ');
}
function render() {
  const max = Math.max(1, ...history.rx, ...history.tx) * 1.15;
  $('downloadPath').setAttribute('d', path(history.rx, max));
  $('uploadPath').setAttribute('d', path(history.tx, max));
  $('maxrate').textContent = fmt(max);
}
function pick(list) {
  const selected = $('iface').value;
  return list.find(x => x.name === selected) || list.find(x => x.name === 'eth0') ||
    list.find(x => x.name.startsWith('wan')) || list[0] || null;
}
function interfaceStatus(deviceName) {
  const match = networkState.find(item =>
    item.l3_device === deviceName || item.device === deviceName || item.interface === deviceName
  );
  if (!match || typeof match.up !== 'boolean') return '状态未知';
  return match.up ? '已连接' : '未连接';
}
function update(data, networkData) {
  interfaces = Array.isArray(data.interfaces) ? data.interfaces : [];
  networkState = networkData && networkData.network_interfaces &&
    Array.isArray(networkData.network_interfaces.interface)
      ? networkData.network_interfaces.interface : [];

  const select = $('iface');
  const old = select.value;
  select.replaceChildren();
  const placeholder = document.createElement('option');
  placeholder.value = '';
  placeholder.textContent = '自动选择接口';
  select.appendChild(placeholder);
  for (const item of interfaces) {
    const option = document.createElement('option');
    option.value = item.name;
    option.textContent = item.name;
    select.appendChild(option);
  }
  if (interfaces.some(item => item.name === old)) select.value = old;

  const chosen = pick(interfaces);
  const sampleTime = Number(data.sample_time_epoch);
  const elapsed = previousSampleTime === null ? 0 : sampleTime - previousSampleTime;
  if (chosen && previous && Number.isFinite(elapsed) && elapsed > 0 && elapsed <= 60) {
    const oldRow = previous.find(item => item.name === chosen.name);
    if (oldRow) {
      const rxDelta = chosen.rx_bytes - oldRow.rx_bytes;
      const txDelta = chosen.tx_bytes - oldRow.tx_bytes;
      if (rxDelta >= 0 && txDelta >= 0) {
        history.rx.push(rxDelta / elapsed);
        history.tx.push(txDelta / elapsed);
        history.rx = history.rx.slice(-60);
        history.tx = history.tx.slice(-60);
        $('download').textContent = fmt(history.rx[history.rx.length - 1]);
        $('upload').textContent = fmt(history.tx[history.tx.length - 1]);
        render();
      } else {
        // Counter reset or interface recreation: discard the old baseline.
        history.rx = [];
        history.tx = [];
        render();
      }
    }
  }
  previous = interfaces.map(item => ({ ...item }));
  previousSampleTime = Number.isFinite(sampleTime) ? sampleTime : null;

  const tableBody = $('interfaces');
  tableBody.replaceChildren();
  if (interfaces.length === 0) {
    const row = document.createElement('tr');
    const cell = document.createElement('td');
    cell.colSpan = 4;
    cell.textContent = '没有检测到网络接口';
    row.appendChild(cell);
    tableBody.appendChild(row);
  } else {
    for (const item of interfaces) {
      const row = document.createElement('tr');
      for (const value of [
        item.name,
        bytes(item.rx_bytes),
        bytes(item.tx_bytes),
        interfaceStatus(item.name)
      ]) {
        const cell = document.createElement('td');
        cell.textContent = value;
        row.appendChild(cell);
      }
      tableBody.appendChild(row);
    }
  }

  if (data.memory_kb && data.memory_kb.total > 0) {
    const total = data.memory_kb.total;
    const used = Math.max(0, total - data.memory_kb.available);
    $('memory').textContent = (used / total * 100).toFixed(0) + '%';
    $('memory-detail').textContent = bytes(used * 1024) + ' / ' + bytes(total * 1024);
  }
  if (Number.isFinite(data.uptime_seconds)) {
    $('uptime').textContent = Math.floor(data.uptime_seconds / 86400) + '天 ' +
      Math.floor(data.uptime_seconds % 86400 / 3600) + '小时';
  }
  $('connection').textContent = '设备已连接';
  $('updated').textContent = '更新于 ' + new Date().toLocaleTimeString();
  $('sample').textContent = '每 5 秒采样';
}
async function poll() {
  try {
    const response = await fetch('/cgi-bin/susu-status', {
      cache: 'no-store', credentials: 'same-origin'
    });
    if (!response.ok) throw Error('HTTP ' + response.status);
    const telemetry = await response.json();

    // Network state is supplementary. A failure here must not break traffic charts.
    let networkData = null;
    try {
      const networkResponse = await fetch('/cgi-bin/susu-network-status', {
        cache: 'no-store', credentials: 'same-origin'
      });
      if (networkResponse.ok) networkData = await networkResponse.json();
    } catch (_) {}

    update(telemetry, networkData);
  } catch (error) {
    $('connection').textContent = '等待本机状态服务';
    $('sample').textContent = '状态接口不可用：' + error.message;
  }
}
$('iface').addEventListener('change', () => {
  history.rx = [];
  history.tx = [];
  previous = null;
  previousSampleTime = null;
  poll();
});
poll();
setInterval(poll, 5000);


const pathButton = $('path-run');
if (pathButton) {
  pathButton.addEventListener('click', async () => {
    const target = $('path-target').value.trim();
    const maxHops = $('path-max-hops').value;
    const asnOptIn = $('asn-optin')?.checked === true;
    const status = $('path-status');
    const summary = $('path-summary');
    const body = $('path-hops');
    const guidance = $('path-guidance');
    pathButton.disabled = true;
    pathButton.textContent = '正在检测…';
    status.textContent = '正在逐跳发送 TTL 探测包，部分节点可能不响应 ICMP。';
    summary.hidden = true;
    body.replaceChildren();
    try {
      const query = new URLSearchParams({ target, max_hops: maxHops });
      const response = await fetch('/cgi-bin/susu-path-diagnostic?' + query.toString(), {
        cache: 'no-store', credentials: 'same-origin'
      });
      const result = await response.json();
      if (!response.ok) throw new Error(result.error || ('HTTP ' + response.status));
      summary.hidden = false;
      summary.replaceChildren();
      const headline = document.createElement('div');
      headline.innerHTML = '<strong>诊断结果</strong>';
      const detail = document.createElement('div');
      detail.textContent = '目标 ' + result.target + ' · 收到响应 ' + result.hop_count +
        ' 跳 / 探测 ' + result.attempted_hops + ' 跳 · ' + result.complexity +
        ' · ' + (result.reached ? '已到达目标' : '未确认到达目标');
      const cgnat = document.createElement('div');
      cgnat.textContent = result.cgnat_hint
        ? '发现运营商共享地址段线索（100.64.0.0/10），建议核对 WAN IPv4 与公网出口地址。'
        : '路径中未发现明确的 100.64.0.0/10 标记；不能据此排除 CGNAT。';
      const ipv6 = document.createElement('div');
      ipv6.textContent = result.ipv6_available
        ? '本机检测到全球单播 IPv6：' + result.ipv6_global_addresses.map(x => x.address + '（' + x.adapter + '）').join('、') +
          '。仍需从外网验证 IPv6 入站可达性。'
        : '本机未检测到全球单播 IPv6 地址；请检查运营商 IPv6、路由器 RA/DHCPv6 与网卡配置。';
      summary.append(headline, detail, cgnat, ipv6);
      if (asnOptIn) {
        status.textContent = '路径检测完成，正在查询公网节点的 ASN 网络归属…';
        const publicHops = result.hops.filter(hop =>
          hop.address && hop.classification === '公网地址或其他');
        for (let i = 0; i < publicHops.length; i += 3) {
          await Promise.all(publicHops.slice(i, i + 3).map(async hop => {
            try {
              const lookup = await fetch('/cgi-bin/susu-asn-lookup?ip=' + encodeURIComponent(hop.address) + '&online=1', {
                cache: 'no-store', credentials: 'same-origin'
              });
              if (lookup.ok) hop.asn_info = await lookup.json();
            } catch (_) { hop.asn_info = { lookup_status: 'unavailable' }; }
          }));
        }
      }
      for (const hop of result.hops) {
        const row = document.createElement('tr');
        const asnText = hop.asn_info && hop.asn_info.asn
          ? 'AS' + hop.asn_info.asn + ' · ' + (hop.asn_info.network_name || '组织名称未知')
          : asnOptIn && hop.address && hop.classification === '公网地址或其他'
            ? '查询不可用 / 无归属数据' : '未查询';
        const values = [hop.hop, hop.address || '—', hop.hostname || '未提供反向 DNS',
          asnText, hop.classification, hop.status, hop.rtt_ms == null ? '超时/未知' : hop.rtt_ms + ' ms'];
        for (const value of values) {
          const cell = document.createElement('td');
          cell.textContent = String(value);
          row.appendChild(cell);
        }
        body.appendChild(row);
      }
      if (!result.hops.length) {
        const row = document.createElement('tr');
        const cell = document.createElement('td');
        cell.colSpan = 7;
        cell.textContent = '没有收到可显示的路径响应。';
        row.appendChild(cell);
        body.appendChild(row);
      }
      guidance.textContent = result.note +
        ' 跳数提示：1–4 跳较短；第 5 跳进入观察区；第 6–7 跳为高复杂度；8 跳以上为极高复杂度。它提示路径复杂性，不等于端口转发必然失败；最终要看 WAN 地址、NAT 类型、协议和入站测试。';
      status.textContent = '检测完成。超时节点可能屏蔽 ICMP，不能直接视为丢包或断网。';
    } catch (error) {
      status.textContent = '检测失败：' + error.message;
    } finally {
      pathButton.disabled = false;
      pathButton.textContent = '开始路径检测';
    }
  });
}


const dualStackButton = $('dualstack-run');
if (dualStackButton) {
  dualStackButton.addEventListener('click', async () => {
    const status = $('dualstack-status');
    const resultBox = $('dualstack-result');
    dualStackButton.disabled = true;
    dualStackButton.textContent = '正在检测双栈网络…';
    status.textContent = '正在检查 WAN 地址、全球 IPv6、默认路由，并分别测试 IPv4 / IPv6 出站连通性。';
    resultBox.hidden = true;
    resultBox.replaceChildren();
    try {
      const response = await fetch('/cgi-bin/susu-dualstack-diagnostic', {
        cache: 'no-store', credentials: 'same-origin'
      });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
      const rows = [
        ['路由器 WAN IPv4', data.wan_ipv4 || data.router_wan_ipv4 || '当前平台无法读取'],
        ['公网出口 IPv4', data.observed_public_ipv4 || '不可用 / 未检测到'],
        ['IPv4 NAT 判断', data.cgnat_assessment === 'likely' ? '疑似 CGNAT / 上游 NAT' :
          data.cgnat_assessment === 'not_indicated' ? 'WAN 与公网出口一致，未发现上游 NAT 线索' :
          data.cgnat_assessment === 'upstream_nat_possible' ? '存在上游 NAT 线索，需进一步确认' : '证据不足，无法判断'],
        ['WAN IPv6 地址', data.wan_ipv6_address || '未读取到'],
        ['IPv6 委派前缀', data.delegated_ipv6_prefix
          ? data.delegated_ipv6_prefix + '/' + (data.delegated_ipv6_prefix_length || '?') : '未读取到'],
        ['全球单播 IPv6', Array.isArray(data.global_ipv6_addresses) && data.global_ipv6_addresses.length
          ? data.global_ipv6_addresses.map(x => typeof x === 'string' ? x : x.address).filter(Boolean).join('、') : '未检测到'],
        ['独立检测到的公网 IPv6', data.observed_public_ipv6 || '不可用 / 未检测到'],
        ['IPv6 默认路由', data.ipv6_default_route ? '存在' : '未检测到 / 未知'],
        ['IPv4 外网出站', data.ipv4_external_test === 'reachable' ? '成功' : '不可用'],
        ['IPv6 外网出站', data.ipv6_external_test === 'reachable' ? '成功' : '不可用'],
        ['IPv6 入站可达性', '尚未测试（需要独立外部 IPv6 网络）']
      ];
      for (const [label, value] of rows) {
        const line = document.createElement('div');
        const strong = document.createElement('strong');
        strong.textContent = label + '：';
        line.append(strong, document.createTextNode(String(value)));
        resultBox.appendChild(line);
      }
      const note = document.createElement('p');
      note.textContent = data.note || data.cgnat_note ||
        '公网 IPv6 出站成功不代表入站端口开放；还需验证 IPv6 防火墙和外部网络访问。';
      resultBox.appendChild(note);
      resultBox.hidden = false;
      status.textContent = '双栈检测完成。未配置的项目显示为未知，不会推断为已开放。';
    } catch (error) {
      status.textContent = '双栈检测失败：' + error.message;
    } finally {
      dualStackButton.disabled = false;
      dualStackButton.textContent = '检测公网 IPv4 / IPv6';
    }
  });
}

async function pollWebGuard() {
  const state = $('webguard-state');
  if (!state) return;
  try {
    const response = await fetch('/cgi-bin/susu-webguard-status', {
      cache: 'no-store', credentials: 'same-origin'
    });
    if (!response.ok) throw new Error('HTTP ' + response.status);
    const data = await response.json();
    $('webguard-state').textContent = String(data.enabled) === '1' ? '防护已启用' : '防护未启用';
    $('webguard-count').textContent = Number(data.blocked_domains || 0).toLocaleString();
    $('webguard-urlhaus').textContent = data.urlhaus_fresh ? '已更新' : '使用缓存 / 未连接';
    $('webguard-phish').textContent = data.openphish_fresh ? '已更新' : '使用缓存 / 未连接';
    $('webguard-updated').textContent = data.updated_at
      ? new Date(Number(data.updated_at) * 1000).toLocaleString() : '尚无成功更新';
    $('webguard-note').textContent = 'DNS 层拦截已覆盖列表中的域名及其子域名。钓鱼由 OpenPhish 情报识别，恶意软件域名由 URLhaus 情报识别；诈骗和高风险域名可加入本地 scam_domain / highrisk_domain 规则。请让终端使用本路由器 DNS；DoH、DoT、VPN 或直接 IP 访问可能绕过 DNS 拦截。情报源不可用时保留上次有效规则，不会清空旧规则。';
  } catch (error) {
    $('webguard-state').textContent = '状态暂不可用';
    $('webguard-note').textContent = '无法读取 WebGuard 状态：' + error.message;
  }
}
pollWebGuard();
setInterval(pollWebGuard, 60000);


async function refreshIp2LocationStatus() {
  const status = $('ip2location-status');
  if (!status) return;
  try {
    const response = await fetch('/cgi-bin/susu-ip2location-status', {
      cache: 'no-store', credentials: 'same-origin'
    });
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
    status.textContent = (data.token_saved ? '下载令牌已加密保存。' : '尚未保存下载令牌。') +
      ' 数据库目录：' + data.database_directory;
  } catch (error) {
    status.textContent = '无法读取数据库状态：' + error.message;
  }
}

const saveIp2LocationButton = $('ip2location-save');
if (saveIp2LocationButton) {
  saveIp2LocationButton.addEventListener('click', async () => {
    const tokenInput = $('ip2location-token');
    const status = $('ip2location-status');
    const token = tokenInput.value.trim();
    if (!token) {
      status.textContent = '请先粘贴 IP2Location 账户中的 Download Token。';
      return;
    }
    saveIp2LocationButton.disabled = true;
    status.textContent = '正在通过本机接口加密保存令牌…';
    try {
      const response = await fetch('/cgi-bin/susu-ip2location-token', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'same-origin',
        cache: 'no-store',
        body: JSON.stringify({ token })
      });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
      tokenInput.value = '';
      status.textContent = data.message || '令牌已加密保存。';
      await refreshIp2LocationStatus();
      // If databases are missing or stale, perform the first refresh immediately.
      if (updateIp2LocationButton) updateIp2LocationButton.click();
    } catch (error) {
      status.textContent = '保存失败：' + error.message;
    } finally {
      saveIp2LocationButton.disabled = false;
    }
  });
}

const updateIp2LocationButton = $('ip2location-update');
if (updateIp2LocationButton) {
  updateIp2LocationButton.addEventListener('click', async () => {
    const status = $('ip2location-status');
    updateIp2LocationButton.disabled = true;
    updateIp2LocationButton.textContent = '正在下载、验证数据库…';
    status.textContent = '正在从 IP2Location 官方 HTTPS 下载 DB11 / ASN LITE 的 IPv4 与 IPv6 数据库。请勿关闭程序。';
    try {
      const response = await fetch('/cgi-bin/susu-ip2location-update', {
        method: 'POST',
        credentials: 'same-origin',
        cache: 'no-store'
      });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
      status.textContent = '数据库更新成功：' + data.files.join('、') +
        '。更新时间：' + new Date(data.updated_at_utc).toLocaleString();
    } catch (error) {
      status.textContent = '数据库更新失败，旧数据库已尽可能保留：' + error.message;
    } finally {
      updateIp2LocationButton.disabled = false;
      updateIp2LocationButton.textContent = '立即检查并更新数据库';
    }
  });
}
refreshIp2LocationStatus();


async function refreshStartupSetting() {
  const checkbox = $('startup-enabled');
  const status = $('startup-state');
  const note = $('startup-note');
  if (!checkbox || !status || !note) return;

  try {
    const response = await fetch('/cgi-bin/susu-startup-status', {
      cache: 'no-store', credentials: 'same-origin'
    });
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
    checkbox.checked = data.enabled === true;
    status.textContent = checkbox.checked ? '已开启' : '未开启';
    note.textContent = data.note;
  } catch (error) {
    checkbox.disabled = true;
    status.textContent = '状态不可用';
    note.textContent = '无法读取 Windows 自启动设置：' + error.message;
  }
}

const startupCheckbox = $('startup-enabled');
if (startupCheckbox) {
  startupCheckbox.addEventListener('change', async () => {
    const note = $('startup-note');
    const status = $('startup-state');
    const requested = startupCheckbox.checked;
    startupCheckbox.disabled = true;
    status.textContent = '正在保存…';
    try {
      const response = await fetch('/cgi-bin/susu-startup', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        credentials: 'same-origin',
        cache: 'no-store',
        body: JSON.stringify({ enabled: requested })
      });
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));
      startupCheckbox.checked = data.enabled === true;
      status.textContent = startupCheckbox.checked ? '已开启' : '未开启';
      note.textContent = data.message;
    } catch (error) {
      startupCheckbox.checked = !requested;
      status.textContent = '保存失败';
      note.textContent = '自启动设置未能保存：' + error.message;
    } finally {
      startupCheckbox.disabled = false;
    }
  });
}
refreshStartupSetting();


async function refreshOpenWrtHostCapabilities() {
  const button = $('openwrt-host-refresh');
  const state = $('openwrt-host-state');
  const details = $('openwrt-host-details');
  const note = $('openwrt-host-note');
  if (!button || !state || !details || !note) return;

  button.disabled = true;
  state.textContent = '检测中…';
  details.textContent = '正在读取本机虚拟化能力…';
  try {
    const response = await fetch('/cgi-bin/susu-openwrt-host-capabilities', {
      cache: 'no-store', credentials: 'same-origin'
    });
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || ('HTTP ' + response.status));

    const host = data.host_probe || {};
    const features = Array.isArray(host.hyperv_features) ? host.hyperv_features : [];
    const featureText = features.length
      ? features.map(x => x.FeatureName + ': ' + x.State).join('；')
      : '未检测到可读取的 Hyper-V 功能状态';
    details.textContent = [
      'Windows: ' + (data.os_description || data.os_version),
      'CPU: ' + (host.cpu_name || '未读取'),
      '固件虚拟化: ' + (host.virtualization_firmware_enabled === true ? '已开启' :
        host.virtualization_firmware_enabled === false ? '未开启' : '未知'),
      'Hypervisor: ' + (host.hypervisor_present === true ? '正在运行' :
        host.hypervisor_present === false ? '未运行' : '未知'),
      'Hyper-V 管理模块: ' + (data.hyperv_management_module_available ? '可用' : '未发现'),
      'Hyper-V 功能: ' + featureText,
      'QEMU: ' + (data.qemu_available ? data.qemu_executable : '未在常见安装目录发现')
    ].join('\n');
    state.textContent = data.probe_error ? '部分检测不可用' : '检测完成';
    note.textContent = data.probe_error
      ? data.probe_error + ' 本次检测为只读操作，没有更改网络。'
      : '只读检测完成；尚未创建虚拟交换机或启动 OpenWrt。下一阶段将依据检测结果选择受支持的虚拟化后端。';
  } catch (error) {
    state.textContent = '检测失败';
    details.textContent = error.message;
    note.textContent = '检测未能完成，现有网络配置未被修改。';
  } finally {
    button.disabled = false;
  }
}
const openWrtHostRefresh = $('openwrt-host-refresh');
if (openWrtHostRefresh) {
  openWrtHostRefresh.addEventListener('click', refreshOpenWrtHostCapabilities);
}
