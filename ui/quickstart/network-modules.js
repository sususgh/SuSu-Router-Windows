(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const api = () => window.SuSuAdminAPI;
  const report = value => { const node = $('network-module-message'); if (node) node.textContent = value; };
  const splitLines = value => value.split(/[\s,]+/).map(x => x.trim()).filter(Boolean);
  function bind(id, action) {
    const node = $(id);
    if (!node) return;
    node.addEventListener('click', async () => {
      try {
        node.disabled = true;
        const result = await action();
        report((result && result.staged ? '已暂存：' : '操作完成：') + id + '。请检查配置后点击“应用已暂存配置”。');
      } catch (error) {
        report('操作失败：' + (error && error.message ? error.message : String(error)));
      } finally { node.disabled = false; }
    });
  }

  bind('dns-cache-save', () => api().setDnsCacheSize(Number($('dns-cache-size').value)));
  bind('dns-record-add', () => api().addDnsRecord($('dns-record-name').value.trim(), $('dns-record-ip').value.trim()));
  bind('ipv6-save', () => api().configureIPv6($('ipv6-interface').value.trim(), {
    ra: $('ipv6-ra').value,
    dhcpv6: $('ipv6-dhcpv6').value,
    ndp: $('ipv6-ndp').value,
    ra_management: $('ipv6-management').value,
    ra_slaac: $('ipv6-slaac').checked ? '1' : '0'
  }));
  bind('vlan-add', () => api().addBridgeVlan(
    $('vlan-device').value.trim(),
    Number($('vlan-id').value),
    splitLines($('vlan-ports').value)
  ));
  bind('isolation-save', () => api().setPortIsolation(
    $('isolation-port').value.trim(), $('isolation-enabled').checked
  ));
  bind('wg-create', () => api().createWireGuardInterface({
    name: $('wg-name').value.trim(),
    private_key: $('wg-private-key').value.trim(),
    addresses: splitLines($('wg-addresses').value),
    listen_port: $('wg-listen-port').value ? Number($('wg-listen-port').value) : undefined
  }));
  bind('wg-peer-add', () => api().addWireGuardPeer($('wg-peer-interface').value.trim(), {
    public_key: $('wg-peer-public-key').value.trim(),
    allowed_ips: splitLines($('wg-peer-allowed-ips').value),
    endpoint_host: $('wg-peer-host').value.trim() || undefined,
    endpoint_port: $('wg-peer-port').value ? Number($('wg-peer-port').value) : undefined,
    persistent_keepalive: Number($('wg-peer-keepalive').value || 25)
  }));
  bind('openvpn-add', () => api().addOpenVpnInstance(
    $('openvpn-name').value.trim(), $('openvpn-config').value.trim(), $('openvpn-enabled').checked ? 1 : 0
  ));
  bind('nat-save', () => api().setZoneMasquerade(
    $('nat-zone').value.trim(), $('nat-enabled').checked
  ));
  bind('firewall-redirect-add', () => api().addFirewallRedirect({
    name: $('redirect-name').value.trim(),
    src: $('redirect-src').value.trim() || 'wan',
    dest: $('redirect-dest').value.trim() || 'lan',
    src_dport: $('redirect-src-port').value.trim(),
    dest_ip: $('redirect-dest-ip').value.trim(),
    dest_port: $('redirect-dest-port').value.trim(),
    proto: $('redirect-proto').value
  }));
  bind('firewall-rule-add', () => api().addFirewallRule({
    name: $('rule-name').value.trim(),
    src: $('rule-src').value.trim(),
    dest: $('rule-dest').value.trim() || undefined,
    dest_port: $('rule-dest-port').value ? Number($('rule-dest-port').value) : undefined,
    proto: $('rule-proto').value,
    target: $('rule-target').value
  }));
})();