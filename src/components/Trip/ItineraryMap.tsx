import { useEffect, useRef, useState } from "react";
import * as atlas from "azure-maps-control";
import "azure-maps-control/dist/atlas.min.css";
import { getMapPinKey, getMapsToken } from "../../services/mapsService";
import type { MapPin, PlaceCandidate } from "../../services/mapsService";
import { useTripStyles } from "./Trip.styles";

const markerColors: Record<MapPin["kind"], string> = {
  race: "#0f2338",
  lodging: "#1f5c46",
  item: "#132c46",
};

function escapeHtml(value: string) {
  return value.replace(/[&<>"']/g, (character) => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;",
  })[character]!);
}

function markerContent(pin: MapPin, selected: boolean) {
  const size = selected ? 28 : 20;
  const shape = pin.kind === "race" ? "border-radius:4px;transform:rotate(45deg);" : "border-radius:50%;";
  const itemRing = pin.kind === "item" ? "outline:2px solid #fff;outline-offset:-5px;" : "";
  const ring = selected ? "box-shadow:0 0 0 4px rgba(19,44,70,.3);" : "box-shadow:0 1px 5px rgba(15,35,56,.35);";
  return `<button type="button" title="${escapeHtml(pin.title)}" aria-label="${escapeHtml(pin.title)}" style="width:${size}px;height:${size}px;padding:0;border:2px solid #fff;${shape}${itemRing}${ring}background:${markerColors[pin.kind]};cursor:pointer;"></button>`;
}

function fitPins(map: atlas.Map, pins: MapPin[]) {
  if (pins.length === 0) return;
  if (pins.length === 1) {
    map.setCamera({ center: [pins[0].longitude, pins[0].latitude], zoom: 13 });
    return;
  }
  const positions = pins.map((pin) => [pin.longitude, pin.latitude] as atlas.data.Position);
  map.setCamera({ bounds: atlas.data.BoundingBox.fromPositions(positions), padding: 48 });
}

export function ItineraryMap({ pins, preview, selectedPinKey, onSelectPin, onUnavailable }: {
  pins: MapPin[];
  preview: PlaceCandidate | null;
  selectedPinKey: string | null;
  onSelectPin: (pin: MapPin) => void;
  onUnavailable: () => void;
}) {
  const styles = useTripStyles();
  const mapElement = useRef<HTMLDivElement>(null);
  const mapRef = useRef<atlas.Map | null>(null);
  const markersRef = useRef<Map<string, atlas.HtmlMarker>>(new Map());
  const previewMarkerRef = useRef<atlas.HtmlMarker | null>(null);
  const previousCameraRef = useRef<atlas.CameraOptions | null>(null);
  const selectedKeyRef = useRef(selectedPinKey);
  const pinsRef = useRef(pins);
  const onSelectRef = useRef(onSelectPin);
  const onUnavailableRef = useRef(onUnavailable);
  const [mapReady, setMapReady] = useState(false);
  const [failed, setFailed] = useState(false);

  selectedKeyRef.current = selectedPinKey;
  pinsRef.current = pins;
  onSelectRef.current = onSelectPin;
  onUnavailableRef.current = onUnavailable;

  useEffect(() => {
    if (failed) return;
    let disposed = false;
    let map: atlas.Map | null = null;
    void getMapsToken().then((token) => {
      if (disposed || !mapElement.current) return;
      map = new atlas.Map(mapElement.current, {
        authOptions: {
          authType: atlas.AuthenticationType.anonymous,
          clientId: token.clientId,
          getToken: (resolve, reject) => {
            void getMapsToken().then((freshToken) => resolve(freshToken.accessToken)).catch(reject);
          },
        },
        language: "en-US",
        style: "road",
      });
      mapRef.current = map;
      const readyMap = map;
      map.events.add("ready", () => {
        if (!disposed) {
          if (!selectedKeyRef.current) fitPins(readyMap, pinsRef.current);
          setMapReady(true);
        }
      });
      map.events.add("error", () => { if (!disposed) setFailed(true); });
    }).catch(() => { if (!disposed) setFailed(true); });

    return () => {
      disposed = true;
      markersRef.current.clear();
      previewMarkerRef.current = null;
      previousCameraRef.current = null;
      mapRef.current = null;
      map?.dispose();
      setMapReady(false);
    };
  }, [failed, pins.length]);

  useEffect(() => {
    if (!failed) return;
    onUnavailableRef.current();
  }, [failed]);

  useEffect(() => {
    const map = mapRef.current;
    if (!map || !mapReady) return;
    for (const marker of markersRef.current.values()) map.markers.remove(marker);
    markersRef.current.clear();
    for (const pin of pins) {
      const marker = new atlas.HtmlMarker({
        anchor: "center",
        position: [pin.longitude, pin.latitude],
        htmlContent: markerContent(pin, getMapPinKey(pin) === selectedKeyRef.current),
      });
      map.markers.add(marker);
      markersRef.current.set(getMapPinKey(pin), marker);
      map.events.add("click", marker, () => onSelectRef.current(pin));
    }
  }, [pins, mapReady]);

  useEffect(() => {
    for (const pin of pins) {
      markersRef.current.get(getMapPinKey(pin))?.setOptions({
        htmlContent: markerContent(pin, getMapPinKey(pin) === selectedPinKey),
      });
    }
    if (!selectedPinKey || !mapReady) return;
    const selected = pins.find((pin) => getMapPinKey(pin) === selectedPinKey);
    if (selected) mapRef.current?.setCamera({ center: [selected.longitude, selected.latitude], zoom: 13 });
  }, [pins, selectedPinKey, mapReady]);

  useEffect(() => {
    if (!mapReady || selectedPinKey || pins.length === 0) return;
    if (mapRef.current) fitPins(mapRef.current, pins);
  }, [pins, mapReady, selectedPinKey]);

  useEffect(() => {
    const map = mapRef.current;
    if (!map || !mapReady) return;
    if (previewMarkerRef.current) {
      map.markers.remove(previewMarkerRef.current);
      previewMarkerRef.current = null;
    }
    if (preview) {
      if (!previousCameraRef.current) {
        const { center, zoom, bearing, pitch } = map.getCamera();
        previousCameraRef.current = { center, zoom, bearing, pitch };
      }
      const marker = new atlas.HtmlMarker({
        anchor: "center",
        position: [preview.longitude, preview.latitude],
        htmlContent: '<div aria-label="Location preview" style="width:20px;height:20px;box-sizing:border-box;border:3px solid #475569;border-radius:50%;background:#fff;box-shadow:0 0 0 4px rgba(71,85,105,.35);"></div>',
      });
      map.markers.add(marker);
      previewMarkerRef.current = marker;
      map.setCamera({ center: [preview.longitude, preview.latitude], zoom: 13 });
    } else if (previousCameraRef.current) {
      map.setCamera(previousCameraRef.current);
      previousCameraRef.current = null;
    }
  }, [preview, mapReady]);

  if (failed) return null;

  return <section className={styles.mapSection} aria-label="Trip map">
    <div className={styles.mapCanvas} ref={mapElement} role="img" aria-label="Map showing trip locations" />
    {!mapReady && <p role="status" className={styles.note}>Loading map...</p>}
    <div className={styles.mapLegend} aria-label="Map legend">
      <span><i className={styles.mapLegendRace} />Race</span>
      <span><i className={styles.mapLegendLodging} />Lodging</span>
      <span><i className={styles.mapLegendItem} />Itinerary</span>
    </div>
  </section>;
}
