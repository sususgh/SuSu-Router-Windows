(() => {
  const byId = id => document.getElementById(id);
  const state = byId('satwan-state');
  if (!state) return;

  const set = (id, value) => {
    const node = byId(id);
    if (node) node.textContent = value;
  };
  const addressList = (items, key) => {
    if (!Array.isArray(items)) return [];
    return items.map(item => item && item[key]).filter(value =>
      typeof value === 'string' && value.length > 0
    );
  };

  async function pollSatelliteWan() {
    try {
      const response = await fetch('/cgi-bin/susu-satellite-wan-status', {
        cache: 'no-store', credentials: 'same-origin'
      });
      if (!response.ok) throw new Error('HTTP ' + response.status);
      const data = await response.json();
      const v4 = data.interface || {};
      const v6 = data.ipv6_interface || {};
      const isUp = v4.up === true;
      set('satwan-state', !data.enabled ? '未启用' : isUp ? '已连接' : '等待链路 / DHCP');
      set('satwan-device', data.device || '未配置');
      set('satwan-ipv4', addressList(v4['ipv4-address'], 'address').join(', ') || '暂无 IPv4 地址');
      set('satwan-ipv6', addressList(v6['ipv6-address'], 'address').join(', ') || '暂无 IPv6 地址');
      set('satwan-metric', String(data.metric || '--'));
      const devices = Array.isArray(data.available_devices) ? data.available_devices : [];
      set('satwan-devices', devices.join(', ') || '未发现可用物理网络接口');
      set('satwan-note', data.enabled
        ? (isUp ? '卫星 WAN 接口已由 netifd 报告为在线。' : '已启用配置，但尚未获得链路或 DHCP 租约。请检查终端、网线、接口和运营商服务。')
        : '模块默认关闭。请先配置专用网卡并在设备本地启用；不会自动接管现有 WAN/LAN。');
    } catch (error) {
      set('satwan-state', '状态服务不可用');
      set('satwan-note', '无法读取卫星 WAN 状态：' + error.message);
    }
  }

  pollSatelliteWan();
  window.setInterval(pollSatelliteWan, 10000);
})();
