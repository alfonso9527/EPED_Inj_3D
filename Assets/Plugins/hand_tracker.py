import sys
import cv2
import mediapipe as mp
import struct
import time
import numpy as np

# Global persistence for marker status
class MarkerState:
    def __init__(self):
        self.hand_markers = [0, 0] # Hysteresis counters for up to 2 hands
        self.last_marker_pose = [None, None] # Last known [x, y] of marker per hand

def main():
    sys.stderr = open("python_debug.log", "a", buffering=1)
    sys.stderr.write(f"\n--- [Python] Marker Focus Started at {time.ctime()} ---\n")
    
    def read_n_bytes(n):
        data = b''
        while len(data) < n:
            chunk = sys.stdin.buffer.read(n - len(data))
            if not chunk: return None
            data += chunk
        return data

    mp_hands = mp.solutions.hands
    hands = mp_hands.Hands(
        static_image_mode=False,
        max_num_hands=2,
        min_detection_confidence=0.5,
        min_tracking_confidence=0.5,
        model_complexity=1 # Higher complexity for better landmarks
    )

    state = MarkerState()

    while True:
        header_data = read_n_bytes(8)
        if not header_data: 
            sys.stderr.write("No header data\n"); sys.stderr.flush()
            break
        width, height = struct.unpack('<II', header_data)
        
        frame_size = width * height * 3
        frame_data = read_n_bytes(frame_size)
        if not frame_data: 
            sys.stderr.write("No frame data\n"); sys.stderr.flush()
            break
        
        # sys.stderr.write(f"[DEBUG] Frame {width}x{height} read\n"); sys.stderr.flush()
            
        try:
            image_bgr = np.frombuffer(frame_data, dtype=np.uint8).reshape((height, width, 3))
            image_rgb = cv2.cvtColor(image_bgr, cv2.COLOR_BGR2RGB)
            results = hands.process(image_rgb)
            
            # --- Robust Marker Detection ---
            hsv = cv2.cvtColor(image_bgr, cv2.COLOR_BGR2HSV)
            # Refined Green Range
            lower_green = np.array([30, 40, 40])
            upper_green = np.array([90, 255, 255])
            mask = cv2.inRange(hsv, lower_green, upper_green)
            mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5,5)))
            mask = cv2.dilate(mask, None, iterations=1)
            
            contours, _ = cv2.findContours(mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE)
            marker_clusters = []
            for cnt in contours:
                area = cv2.contourArea(cnt)
                if area > 150:
                    M = cv2.moments(cnt)
                    if M["m00"] > 0:
                        marker_clusters.append({
                            'center': (int(M["m10"] / M["m00"]), int(M["m01"] / M["m00"])),
                            'area': area
                        })

            candidates = {0: [], 1: []}
            out_hands_data = []

            if results.multi_hand_landmarks:
                for idx, hand_landmarks in enumerate(results.multi_hand_landmarks):
                    if not results.multi_handedness or idx >= len(results.multi_handedness):
                        continue
                        
                    classification = results.multi_handedness[idx].classification[0]
                    # Mirror Fix: "Left" label -> 1 (Right), "Right" label -> 0 (Left)
                    handedness_id = 1 if classification.label == "Left" else 0
                    score = classification.score
                    
                    # 1. Calculate best marker for this hand candidate
                    wrist = hand_landmarks.landmark[0]
                    wx, wy = int(wrist.x * width), int(wrist.y * height)
                    
                    best_m_score = -1
                    found_marker = False
                    
                    for cluster in marker_clusters:
                        c = cluster['center']
                        dist = ((c[0] - wx)**2 + (c[1] - wy)**2)**0.5
                        if dist < 150: 
                            m_score = cluster['area'] / (dist + 1)
                            if m_score > best_m_score:
                                best_m_score = m_score
                                found_marker = True
                    
                    # Store candidate
                    candidates[handedness_id].append({
                        'landmarks': hand_landmarks,
                        'score': score,
                        'found_marker': found_marker,
                        'marker_score': best_m_score
                    })

            # Process candidates for each slot
            for slot_id in [0, 1]:
                slot_cands = candidates[slot_id]
                if not slot_cands:
                    # Update hysteresis: no hand found -> fast decay
                    state.hand_markers[slot_id] = max(state.hand_markers[slot_id] - 1, 0)
                    continue

                # Filter: Pick Best Candidate
                # Priority: Has Marker > Higher Marker Score > Higher Confidence
                best_cand = sorted(slot_cands, key=lambda x: (x['found_marker'], x['marker_score'], x['score']), reverse=True)[0]

                # Update Hysteresis
                if best_cand['found_marker']:
                    state.hand_markers[slot_id] = min(state.hand_markers[slot_id] + 3, 15)
                else:
                    state.hand_markers[slot_id] = max(state.hand_markers[slot_id] - 1, 0)
                
                final_has_marker = 1 if state.hand_markers[slot_id] > 0 else 0
                
                # Pack Best Hand
                hand_bytes = struct.pack('<IfI', slot_id, best_cand['score'], final_has_marker)
                for lm in best_cand['landmarks'].landmark:
                    hand_bytes += struct.pack('<fff', lm.x, lm.y, lm.z)
                out_hands_data.append(hand_bytes)

            # --- Critical: ALWAYS send num_hands first ---
            sys.stdout.buffer.write(struct.pack('<I', len(out_hands_data)))
            for h in out_hands_data:
                sys.stdout.buffer.write(h)
            sys.stdout.buffer.flush()

        except Exception as e:
            sys.stderr.write(f"[Python Error] {str(e)}\n")
            sys.stderr.flush()
            try:
                sys.stdout.buffer.write(struct.pack('<I', 0))
                sys.stdout.buffer.flush()
            except: pass

if __name__ == "__main__":
    main()
