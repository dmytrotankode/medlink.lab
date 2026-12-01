<template>
  <div data-testid="routeMap">
    <div v-show="mapReady" ref="map" class="route-map" />
    <q-list v-if="!mapReady || showList" dense separator bordered class="q-mt-sm">
      <q-item v-for="p in points" :key="p.id">
        <q-item-section>
          <q-item-label>{{ kindLabel(p.kind) }} · {{ p.departmentName || '—' }} · {{ p.manifestNumber }}</q-item-label>
          <q-item-label caption>{{ time(p.scannedAt) }}<span v-if="p.temperature != null"> · {{ p.temperature }} °C</span></q-item-label>
        </q-item-section>
        <q-item-section side><a :href="link(p)" target="_blank" rel="noopener">{{ Number(p.latitude).toFixed(4) }}, {{ Number(p.longitude).toFixed(4) }}</a></q-item-section>
      </q-item>
      <q-item v-if="!points.length"><q-item-section class="text-grey-6">{{ $tr('Геоміток за період немає') }}</q-item-section></q-item>
    </q-list>
  </div>
</template>

<script>
import { formatDateTime } from '../../utils/format';

const KINDS = { PICKUP: 'Забір', STOP: 'Зупинка', ARRIVAL: 'Прибуття' };
const COLORS = { PICKUP: '#1976d2', STOP: '#f2c037', ARRIVAL: '#21ba45' };

/**
 * Геомітки маршруту: карта Leaflet з плитками OpenStreetMap; якщо бібліотека або плитки недоступні (немає мережі),
 * показується список точок із посиланнями на карту.
 */
export default {
  name: 'RouteMap',
  props: { points: { type: Array, default: () => [] } },
  data () { return { mapReady: false, showList: false }; },
  watch: { points () { this.draw(); } },
  mounted () { this.init(); },
  beforeDestroy () { if (this.map) { this.map.remove(); this.map = null; } },
  methods: {
    kindLabel (k) { return this.$tr(KINDS[k] || k); },
    time: formatDateTime,
    link (p) { return `https://www.openstreetmap.org/?mlat=${p.latitude}&mlon=${p.longitude}#map=16/${p.latitude}/${p.longitude}`; },
    async init () {
      try {
        const L = (await import('leaflet')).default || (await import('leaflet'));
        await import('leaflet/dist/leaflet.css');
        this.L = L;
        this.map = L.map(this.$refs.map, { zoomControl: true }).setView([50.45, 30.52], 12);
        let failed = 0;
        const tiles = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', { maxZoom: 19, attribution: '&copy; OpenStreetMap' });
        tiles.on('tileerror', () => { failed++; if (failed > 3) this.showList = true; });
        tiles.addTo(this.map);
        this.layer = L.layerGroup().addTo(this.map);
        this.mapReady = true;
        this.$nextTick(() => { this.map.invalidateSize(); this.draw(); });
      } catch (e) {
        this.mapReady = false;
      }
    },
    draw () {
      if (!this.map || !this.L) return;
      const L = this.L;
      this.layer.clearLayers();
      const pts = this.points.filter(p => p.latitude != null && p.longitude != null);
      pts.forEach(p => {
        L.circleMarker([p.latitude, p.longitude], { radius: 8, color: '#37474f', weight: 1, fillColor: COLORS[p.kind] || '#607d8b', fillOpacity: 0.9 })
          .bindPopup(`${this.kindLabel(p.kind)} · ${p.departmentName || ''}<br>${p.manifestNumber || ''}<br>${this.time(p.scannedAt)}`)
          .addTo(this.layer);
      });
      if (pts.length > 1) L.polyline(pts.map(p => [p.latitude, p.longitude]), { color: '#1976d2', weight: 2, dashArray: '4 4' }).addTo(this.layer);
      if (pts.length) this.map.fitBounds(L.latLngBounds(pts.map(p => [p.latitude, p.longitude])), { padding: [30, 30], maxZoom: 15 });
    }
  }
};
</script>

<style scoped>
.route-map { height: 360px; width: 100%; border-radius: 4px; }
</style>
