import type { DeliveryAreaDto, GeoPointDto } from '@orbe/api-client';

/** "lat,lng" por linha → pontos (linhas inválidas são ignoradas). */
export function parsePolygon(text: string): GeoPointDto[] {
  return text
    .split('\n')
    .map((line) => line.split(',').map((x) => Number(x.trim())))
    .filter((p) => p.length === 2 && p.every((n) => Number.isFinite(n)))
    .map(([latitude, longitude]) => ({ latitude: latitude!, longitude: longitude! }));
}

export function polygonText(points: GeoPointDto[]): string {
  return points.map((p) => `${p.latitude},${p.longitude}`).join('\n');
}

const KM_PER_DEG_LAT = 111.32;

/**
 * Desenho simples das áreas (sem serviço de mapas): círculos das faixas por distância centrados na unidade
 * e polígonos projetados em km. A escala cabe a maior distância cadastrada.
 */
export function areaCircles(areas: DeliveryAreaDto[], origin: { lat: number; lng: number }, size: number) {
  const kmPerDegLng = KM_PER_DEG_LAT * Math.cos((origin.lat * Math.PI) / 180);
  const toKm = (p: GeoPointDto) => ({ x: (p.longitude - origin.lng) * kmPerDegLng, y: (p.latitude - origin.lat) * KM_PER_DEG_LAT });
  const radii = areas.filter((a) => a.kind === 'Radius' && a.maxKm).map((a) => a.maxKm!);
  const polyKm = areas.filter((a) => a.kind === 'Polygon').flatMap((a) => a.polygon.map(toKm)).map((p) => Math.max(Math.abs(p.x), Math.abs(p.y)));
  const maxKm = Math.max(1, ...radii, ...polyKm);
  const scale = (size / 2 - 12) / maxKm;
  const circles = areas
    .filter((a) => a.kind === 'Radius' && a.maxKm)
    .sort((a, b) => a.maxKm! - b.maxKm!)
    .map((a) => ({ id: a.id, r: a.maxKm! * scale, label: `${a.name} · ${a.maxKm} km` }));
  const polygons = areas
    .filter((a) => a.kind === 'Polygon' && a.polygon.length >= 3)
    .map((a) => ({ id: a.id, points: a.polygon.map(toKm).map((p) => `${size / 2 + p.x * scale},${size / 2 - p.y * scale}`).join(' ') }));
  return { circles, polygons, scale };
}
