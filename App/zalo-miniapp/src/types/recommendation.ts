import { HomeLocation, Sport, CourtEnvironment } from './player';

export type ParsedBy = 'gemini' | 'keywords' | 'form';
export type WeatherCondition = 'rain' | 'hot' | 'windy' | 'nice' | 'unknown';

export interface ParsedQuery {
  sport: Sport | null;
  date: string | null;
  time: string | null;
  radiusKm: number | null;
  parsedBy: ParsedBy;
}

export interface ScoreBreakdown { g: number; t: number; w: number; h: number; p: number }
export interface ScoreWeights { distance: number; time: number; weather: number; habit: number; price: number }

export interface RecommendationItem {
  courtId: string;
  venueId: string;
  venueName: string;
  venueAddress: string;
  lat: number;
  lng: number;
  courtName: string;
  sport: Sport;
  environment: CourtEnvironment;
  date: string;
  startHour: number;
  startAt: string;
  endAt: string;
  distanceKm: number;
  price: number;
  isVip: boolean;
  score: number;
  breakdown: ScoreBreakdown;
  weather: { condition: WeatherCondition; rainProb: number | null; tempC: number | null; windKmh: number | null; uvIndex: number | null };
  reason: string;
  warning: string | null;
}

export interface RecommendationResponse {
  parsed: ParsedQuery;
  location: HomeLocation;
  timeWindowHours: number;
  weights: ScoreWeights;
  items: RecommendationItem[];
  candidateCount: number;
  weatherAvailable: boolean;
  suggestionLogId: string;
  note: string | null;
  serverNow: string;
}

export interface RecommendationRequest {
  text?: string;
  sport?: Sport;
  date?: string;
  time?: string;
  radiusKm?: number;
  lat?: number;
  lng?: number;
}
