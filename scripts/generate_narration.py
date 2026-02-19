#!/usr/bin/env python3
"""
Generate narration audio using Chatterbox-Turbo server.
Usage: python generate_narration.py "Text to speak" output.wav

Calls the Chatterbox server on localhost:5114.
"""
import sys
import os
import subprocess
import urllib.request
import json

CHATTERBOX_PORT = 5114

def generate(text, output_path):
    print(f"Calling Chatterbox on localhost:{CHATTERBOX_PORT}...", file=sys.stderr)
    print(f"Text: {text[:80]}...", file=sys.stderr)
    
    # Escape text for JSON
    escaped_text = text.replace('\\', '\\\\').replace('"', '\\"').replace('\n', ' ')
    
    payload = json.dumps({"text": escaped_text}).encode('utf-8')
    
    req = urllib.request.Request(
        f"http://localhost:{CHATTERBOX_PORT}/tts",
        data=payload,
        headers={"Content-Type": "application/json"}
    )
    
    try:
        with urllib.request.urlopen(req, timeout=120) as response:
            audio_data = response.read()
            
        with open(output_path, 'wb') as f:
            f.write(audio_data)
        
        size = os.path.getsize(output_path)
        print(f"Generated {size} bytes: {output_path}", file=sys.stderr)
        return output_path
        
    except Exception as ex:
        print(f"Error: {ex}", file=sys.stderr)
        return None

if __name__ == "__main__":
    if len(sys.argv) < 3:
        print("Usage: python generate_narration.py 'text' output.wav")
        sys.exit(1)
    
    text = sys.argv[1]
    output = sys.argv[2]
    result = generate(text, output)
    sys.exit(0 if result else 1)
