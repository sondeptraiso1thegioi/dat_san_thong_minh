export interface GeocodeResult {
  label: string;
  fullAddress: string;
  lat: number;
  lng: number;
  /** Chỉ khớp tên đường/phường, chưa khớp số nhà hay công trình. */
  approximate: boolean;
}
